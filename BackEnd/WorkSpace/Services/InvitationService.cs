using Microsoft.EntityFrameworkCore;
using Npgsql;
using WorkSpace.Data;
using WorkSpace.Models;

namespace WorkSpace.Services;

public record MyInvitationResponse(Guid Id, string OrganizationName, OrganizationRole Role);

/// <summary>Lời mời gửi tới email của người đang đăng nhập.</summary>
public class InvitationService(AppDbContext db, IAuditService audit)
{
    public Task<List<MyInvitationResponse>> ListAsync(Guid userId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        return (
            from invitation in db.OrganizationInvitations
            join user in db.Users on invitation.Email equals user.Email
            join organization in db.Organizations on invitation.OrganizationId equals organization.Id
            where user.Id == userId && user.IsActive && organization.IsActive
                && invitation.AcceptedAt == null && invitation.RevokedAt == null && invitation.ExpiresAt > now
            select new MyInvitationResponse(invitation.Id, organization.Name, invitation.Role))
            .ToListAsync(ct);
    }

    /// <summary>Trả về null nếu thành công, ngược lại là thông báo lỗi.</summary>
    public async Task<string?> RespondAsync(Guid userId, Guid invitationId, bool accept, CancellationToken ct)
    {
        const string invalid = "Lời mời không hợp lệ hoặc đã hết hạn.";
        if ((await ListAsync(userId, ct)).All(x => x.Id != invitationId))
        {
            return invalid;
        }

        var invitation = await db.OrganizationInvitations.AsNoTracking().FirstAsync(x => x.Id == invitationId, ct);
        var now = DateTime.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var pending = db.OrganizationInvitations
            .Where(x => x.Id == invitationId && x.AcceptedAt == null && x.RevokedAt == null && x.ExpiresAt > now);
        var claimed = accept
            ? await pending.ExecuteUpdateAsync(s => s.SetProperty(x => x.AcceptedAt, now).SetProperty(x => x.UpdatedAt, now), ct)
            : await pending.ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now).SetProperty(x => x.UpdatedAt, now), ct);
        if (claimed == 0)
        {
            return invalid;
        }

        if (accept)
        {
            db.OrganizationMembers.Add(new OrganizationMember
            {
                OrganizationId = invitation.OrganizationId,
                UserId = userId,
                Role = invitation.Role,
                JoinedAt = now,
            });
        }

        audit.Add(invitation.OrganizationId, userId,
            accept ? "invitation.accepted" : "invitation.declined", "invitation", invitationId);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return "Bạn đã là thành viên của tổ chức này.";
        }

        await transaction.CommitAsync(ct);
        return null;
    }
}
