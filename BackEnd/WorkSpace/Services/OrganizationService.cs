using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using WorkSpace.Data;
using WorkSpace.DTO;
using WorkSpace.Models;

namespace WorkSpace.Services;

public class OrganizationService(AppDbContext db, EmailQueue emails, IAuditService audit, IConfiguration config)
{
    private const int InvitationDays = 7;

    private const string OrganizationNotFound = "Không tìm thấy tổ chức.";

    private const string BadInvitation = "Lời mời không hợp lệ hoặc đã hết hạn.";

    private const string MemberNotFound = "Không tìm thấy thành viên.";

    private const string LastOwner = "Tổ chức phải còn ít nhất một Owner.";

    public async Task<ServiceResult<OrganizationResponse>> CreateAsync(
        Guid userId, CreateOrganizationRequest request, CancellationToken ct)
    {
        var name = (request.Name ?? string.Empty).Trim();
        if (name.Length is 0 or > 200 || name.Any(char.IsControl))
        {
            return Fail<OrganizationResponse>(ServiceError.Validation, "Tên tổ chức phải từ 1 đến 200 ký tự.");
        }

        var organization = new Organization
        {
            Name = name,
            Slug = CreateSlug(name),
            CreatedByUserId = userId,
        };
        db.Organizations.Add(organization);

        db.OrganizationMembers.Add(new OrganizationMember
        {
            OrganizationId = organization.Id,
            UserId = userId,
            Role = OrganizationRole.Owner,
            JoinedAt = DateTime.UtcNow,
        });

        audit.Add(organization.Id, userId, "organization.created", "organization", organization.Id);
        await db.SaveChangesAsync(ct);

        return ServiceResult<OrganizationResponse>.Ok(
            new OrganizationResponse(organization.Id, organization.Name, organization.Slug, OrganizationRole.Owner));
    }

    public async Task<List<OrganizationResponse>> ListMineAsync(Guid userId, CancellationToken ct) =>
        await (
            from member in db.OrganizationMembers.AsNoTracking()
            join organization in db.Organizations.AsNoTracking() on member.OrganizationId equals organization.Id
            where member.UserId == userId && member.Status == MemberStatus.Active && organization.IsActive
            orderby organization.Name
            select new OrganizationResponse(organization.Id, organization.Name, organization.Slug, member.Role))
        .ToListAsync(ct);

    public async Task<ServiceResult<List<MemberResponse>>> ListMembersAsync(
        Guid userId, Guid organizationId, CancellationToken ct)
    {
        if (await GetMyRoleAsync(userId, organizationId, ct) is null)
        {
            return Fail<List<MemberResponse>>(ServiceError.NotFound, OrganizationNotFound);
        }

        var members = await (
            from member in db.OrganizationMembers.AsNoTracking()
            join user in db.Users.AsNoTracking() on member.UserId equals user.Id
            where member.OrganizationId == organizationId
            orderby member.JoinedAt
            select new MemberResponse(user.Id, user.Email, user.FullName, member.Role, member.Status, member.JoinedAt))
            .ToListAsync(ct);

        return ServiceResult<List<MemberResponse>>.Ok(members);
    }

    public async Task<ServiceResult<InvitationResponse>> InviteAsync(
        Guid userId, Guid organizationId, InviteMemberRequest request, CancellationToken ct)
    {
        var myRole = await GetMyRoleAsync(userId, organizationId, ct);
        if (myRole is null)
        {
            return Fail<InvitationResponse>(ServiceError.NotFound, OrganizationNotFound);
        }

        if (myRole == OrganizationRole.Member)
        {
            return Fail<InvitationResponse>(ServiceError.Forbidden, "Chỉ Owner hoặc Admin được mời thành viên.");
        }

        var role = request.Role ?? OrganizationRole.Member;
        if (role is not (OrganizationRole.Admin or OrganizationRole.Member))
        {
            return Fail<InvitationResponse>(ServiceError.Validation, "Vai trò mời phải là Admin hoặc Member.");
        }

        if (role == OrganizationRole.Admin && myRole != OrganizationRole.Owner)
        {
            return Fail<InvitationResponse>(ServiceError.Forbidden, "Chỉ Owner được mời Admin.");
        }

        var email = Normalize(request.Email);
        if (email.Length > 320 || !new EmailAddressAttribute().IsValid(email))
        {
            return Fail<InvitationResponse>(ServiceError.Validation, "Email không hợp lệ.");
        }

        var alreadyMember = await (
            from member in db.OrganizationMembers
            join user in db.Users on member.UserId equals user.Id
            where member.OrganizationId == organizationId && user.Email == email
            select member.Id).AnyAsync(ct);
        if (alreadyMember)
        {
            return Fail<InvitationResponse>(ServiceError.Conflict, "Người này đã là thành viên.");
        }

        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var now = DateTime.UtcNow;

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Khóa dòng tổ chức để hai lời mời đồng thời không cùng còn hiệu lực.
        await db.Organizations
            .Where(x => x.Id == organizationId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedAt, now), ct);

        // Lời mời mới thay thế lời mời cũ chưa dùng.
        await db.OrganizationInvitations
            .Where(x => x.OrganizationId == organizationId && x.Email == email
                && x.AcceptedAt == null && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now).SetProperty(x => x.UpdatedAt, now), ct);

        var invitation = new OrganizationInvitation
        {
            OrganizationId = organizationId,
            Email = email,
            Role = role,
            TokenHash = TokenService.Hash(token),
            InvitedByUserId = userId,
            ExpiresAt = now.AddDays(InvitationDays),
        };
        db.OrganizationInvitations.Add(invitation);
        audit.Add(organizationId, userId, "invitation.created", "invitation", invitation.Id, new { email, role = role.ToString() });

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var organizationName = await db.Organizations
            .Where(x => x.Id == organizationId)
            .Select(x => x.Name)
            .FirstAsync(ct);

        var frontendUrl = (config["Frontend:BaseUrl"] ?? "http://localhost:4200").TrimEnd('/');

        emails.Enqueue(new EmailMessage(
            email,
            $"Lời mời tham gia {organizationName} trên WorkSpace",
            $"Bạn được mời tham gia tổ chức {organizationName}.\n"
            + $"Đăng nhập bằng email này để xem và xác nhận lời mời:\n{frontendUrl}/\n"
            + $"Lời mời có hiệu lực trong {InvitationDays} ngày."));

        return ServiceResult<InvitationResponse>.Ok(
            new InvitationResponse(invitation.Id, invitation.Email, invitation.Role, invitation.ExpiresAt));
    }

    /// <summary>Xem lời mời trước khi nhận, không thay đổi dữ liệu.</summary>
    public async Task<ServiceResult<InvitationPreviewResponse>> PreviewAsync(
        Guid userId, AcceptInvitationRequest request, CancellationToken ct)
    {
        var hash = TokenService.Hash((request.Token ?? string.Empty).Trim());
        var now = DateTime.UtcNow;

        var preview = await (
            from invitation in db.OrganizationInvitations
            join organization in db.Organizations on invitation.OrganizationId equals organization.Id
            join user in db.Users on invitation.Email equals user.Email
            where invitation.TokenHash == hash && user.Id == userId && user.IsActive && organization.IsActive
                && invitation.AcceptedAt == null && invitation.RevokedAt == null && invitation.ExpiresAt > now
            select new InvitationPreviewResponse(organization.Name, invitation.Role))
            .FirstOrDefaultAsync(ct);

        return preview is null
            ? Fail<InvitationPreviewResponse>(ServiceError.NotFound, BadInvitation)
            : ServiceResult<InvitationPreviewResponse>.Ok(preview);
    }

    public async Task<ServiceResult<OrganizationResponse>> AcceptAsync(
        Guid userId, AcceptInvitationRequest request, CancellationToken ct)
    {
        var hash = TokenService.Hash((request.Token ?? string.Empty).Trim());
        var now = DateTime.UtcNow;

        var invitation = await db.OrganizationInvitations.AsNoTracking()
            .FirstOrDefaultAsync(x => x.TokenHash == hash, ct);
        var email = await db.Users
            .Where(x => x.Id == userId && x.IsActive)
            .Select(x => x.Email)
            .FirstOrDefaultAsync(ct);

        // Mã chỉ dùng được bởi đúng email được mời.
        if (invitation is null || invitation.Email != email)
        {
            return Fail<OrganizationResponse>(ServiceError.NotFound, BadInvitation);
        }

        var organization = await db.Organizations.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == invitation.OrganizationId && x.IsActive, ct);
        if (organization is null)
        {
            return Fail<OrganizationResponse>(ServiceError.NotFound, BadInvitation);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var claimed = await db.OrganizationInvitations
            .Where(x => x.Id == invitation.Id && x.AcceptedAt == null && x.RevokedAt == null && x.ExpiresAt > now)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.AcceptedAt, now).SetProperty(x => x.UpdatedAt, now), ct);
        if (claimed == 0)
        {
            return Fail<OrganizationResponse>(ServiceError.NotFound, BadInvitation);
        }

        db.OrganizationMembers.Add(new OrganizationMember
        {
            OrganizationId = organization.Id,
            UserId = userId,
            Role = invitation.Role,
            JoinedAt = now,
        });
        audit.Add(organization.Id, userId, "invitation.accepted", "invitation", invitation.Id);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Fail<OrganizationResponse>(ServiceError.Conflict, "Bạn đã là thành viên của tổ chức này.");
        }

        await transaction.CommitAsync(ct);

        return ServiceResult<OrganizationResponse>.Ok(
            new OrganizationResponse(organization.Id, organization.Name, organization.Slug, invitation.Role));
    }

    public async Task<ServiceResult<bool>> ChangeRoleAsync(
        Guid userId, Guid organizationId, Guid targetUserId, ChangeRoleRequest request, CancellationToken ct)
    {
        if (request.Role is not { } role || !Enum.IsDefined(role))
        {
            return Fail<bool>(ServiceError.Validation, "Vai trò phải là Owner, Admin hoặc Member.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockOrganizationAsync(organizationId, ct);

        var myRole = await GetMyRoleAsync(userId, organizationId, ct);
        if (myRole is null)
        {
            return Fail<bool>(ServiceError.NotFound, OrganizationNotFound);
        }

        if (myRole != OrganizationRole.Owner)
        {
            return Fail<bool>(ServiceError.Forbidden, "Chỉ Owner được đổi vai trò.");
        }

        var target = await db.OrganizationMembers
            .FirstOrDefaultAsync(x => x.OrganizationId == organizationId && x.UserId == targetUserId, ct);
        if (target is null)
        {
            return Fail<bool>(ServiceError.NotFound, MemberNotFound);
        }

        if (target.Role == OrganizationRole.Owner && role != OrganizationRole.Owner
            && await CountOwnersAsync(organizationId, ct) <= 1)
        {
            return Fail<bool>(ServiceError.Conflict, LastOwner);
        }

        audit.Add(organizationId, userId, "member.role_changed", "user", targetUserId,
            new { from = target.Role.ToString(), to = role.ToString() });
        target.Role = role;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return ServiceResult<bool>.Ok(true);
    }

    /// <summary>Xóa thành viên; nếu targetUserId là chính mình thì là rời tổ chức.</summary>
    public async Task<ServiceResult<bool>> RemoveMemberAsync(
        Guid userId, Guid organizationId, Guid targetUserId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockOrganizationAsync(organizationId, ct);

        var myRole = await GetMyRoleAsync(userId, organizationId, ct);
        if (myRole is null)
        {
            return Fail<bool>(ServiceError.NotFound, OrganizationNotFound);
        }

        var target = await db.OrganizationMembers
            .FirstOrDefaultAsync(x => x.OrganizationId == organizationId && x.UserId == targetUserId, ct);
        if (target is null)
        {
            return Fail<bool>(ServiceError.NotFound, MemberNotFound);
        }

        var allowed = targetUserId == userId
            || myRole == OrganizationRole.Owner
            || (myRole == OrganizationRole.Admin && target.Role == OrganizationRole.Member);
        if (!allowed)
        {
            return Fail<bool>(ServiceError.Forbidden, "Bạn không có quyền xóa thành viên này.");
        }

        if (target.Role == OrganizationRole.Owner && await CountOwnersAsync(organizationId, ct) <= 1)
        {
            return Fail<bool>(ServiceError.Conflict, LastOwner);
        }

        // Rời tổ chức thì rời luôn mọi dự án của tổ chức.
        await db.ProjectMembers
            .Where(x => x.OrganizationId == organizationId && x.UserId == targetUserId)
            .ExecuteDeleteAsync(ct);

        db.OrganizationMembers.Remove(target);
        audit.Add(organizationId, userId, "member.removed", "user", targetUserId);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return ServiceResult<bool>.Ok(true);
    }

    /// <summary>Các lời mời còn hiệu lực.</summary>
    public async Task<ServiceResult<List<InvitationResponse>>> ListInvitationsAsync(
        Guid userId, Guid organizationId, CancellationToken ct)
    {
        var myRole = await GetMyRoleAsync(userId, organizationId, ct);
        if (myRole is null)
        {
            return Fail<List<InvitationResponse>>(ServiceError.NotFound, OrganizationNotFound);
        }

        if (myRole == OrganizationRole.Member)
        {
            return Fail<List<InvitationResponse>>(ServiceError.Forbidden, "Chỉ Owner hoặc Admin được xem lời mời.");
        }

        var now = DateTime.UtcNow;
        var invitations = await db.OrganizationInvitations.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId
                && x.AcceptedAt == null && x.RevokedAt == null && x.ExpiresAt > now)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new InvitationResponse(x.Id, x.Email, x.Role, x.ExpiresAt))
            .ToListAsync(ct);

        return ServiceResult<List<InvitationResponse>>.Ok(invitations);
    }

    public async Task<ServiceResult<bool>> RevokeInvitationAsync(
        Guid userId, Guid organizationId, Guid invitationId, CancellationToken ct)
    {
        var myRole = await GetMyRoleAsync(userId, organizationId, ct);
        if (myRole is null)
        {
            return Fail<bool>(ServiceError.NotFound, OrganizationNotFound);
        }

        if (myRole == OrganizationRole.Member)
        {
            return Fail<bool>(ServiceError.Forbidden, "Chỉ Owner hoặc Admin được thu hồi lời mời.");
        }

        var now = DateTime.UtcNow;
        var pending = db.OrganizationInvitations.Where(x => x.Id == invitationId
            && x.OrganizationId == organizationId && x.AcceptedAt == null && x.RevokedAt == null);

        // Admin không được thu hồi lời mời vai trò Admin (chỉ Owner mời được Admin).
        if (myRole == OrganizationRole.Admin)
        {
            pending = pending.Where(x => x.Role == OrganizationRole.Member);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var revoked = await pending.ExecuteUpdateAsync(
            s => s.SetProperty(x => x.RevokedAt, now).SetProperty(x => x.UpdatedAt, now), ct);
        if (revoked == 0)
        {
            return Fail<bool>(ServiceError.NotFound, "Không tìm thấy lời mời.");
        }

        audit.Add(organizationId, userId, "invitation.revoked", "invitation", invitationId);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return ServiceResult<bool>.Ok(true);
    }

    // Khóa dòng tổ chức để các thao tác về thành viên chạy lần lượt (giữ luôn còn ít nhất một Owner).
    private Task<int> LockOrganizationAsync(Guid organizationId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        return db.Organizations
            .Where(x => x.Id == organizationId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedAt, now), ct);
    }

    private Task<int> CountOwnersAsync(Guid organizationId, CancellationToken ct) =>
        db.OrganizationMembers.CountAsync(
            x => x.OrganizationId == organizationId && x.Role == OrganizationRole.Owner
                && x.Status == MemberStatus.Active,
            ct);

    /// <summary>Vai trò của người dùng trong tổ chức; null nếu không phải thành viên đang hoạt động.</summary>
    private async Task<OrganizationRole?> GetMyRoleAsync(Guid userId, Guid organizationId, CancellationToken ct) =>
        await (
            from member in db.OrganizationMembers
            join organization in db.Organizations on member.OrganizationId equals organization.Id
            where member.OrganizationId == organizationId && member.UserId == userId
                && member.Status == MemberStatus.Active && organization.IsActive
            select (OrganizationRole?)member.Role)
        .FirstOrDefaultAsync(ct);

    // Bỏ dấu tiếng Việt, thêm đuôi ngẫu nhiên để không trùng.
    private static string CreateSlug(string name)
    {
        var builder = new StringBuilder();
        foreach (var c in name.ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsAsciiLetterOrDigit(c))
            {
                builder.Append(c);
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        var text = builder.ToString().Trim('-');
        if (text.Length > 80)
        {
            text = text[..80].TrimEnd('-');
        }

        var suffix = Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();
        return text.Length == 0 ? suffix : $"{text}-{suffix}";
    }

    private static string Normalize(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    private static ServiceResult<T> Fail<T>(ServiceError error, string message) => ServiceResult<T>.Fail(error, message);
}
