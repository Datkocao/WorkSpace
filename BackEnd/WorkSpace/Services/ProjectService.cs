using Microsoft.EntityFrameworkCore;
using Npgsql;
using WorkSpace.Data;
using WorkSpace.DTO;
using WorkSpace.Models;

namespace WorkSpace.Services;

public class ProjectService(AppDbContext db, IAuditService audit)
{
    private const string ProjectNotFound = "Không tìm thấy dự án.";

    private const string NoPermission = "Chỉ Owner, Admin hoặc Manager của dự án được làm việc này.";

    public async Task<ServiceResult<ProjectResponse>> CreateAsync(
        Guid userId, Guid organizationId, CreateProjectRequest request, CancellationToken ct)
    {
        var orgRole = await GetOrganizationRoleAsync(userId, organizationId, ct);
        if (orgRole is null)
        {
            return Fail<ProjectResponse>(ServiceError.NotFound, "Không tìm thấy tổ chức.");
        }

        if (orgRole == OrganizationRole.Member)
        {
            return Fail<ProjectResponse>(ServiceError.Forbidden, "Chỉ Owner hoặc Admin được tạo dự án.");
        }

        var name = (request.Name ?? string.Empty).Trim();
        var code = (request.Code ?? string.Empty).Trim().ToUpperInvariant();
        var description = request.Description?.Trim();

        if (name.Length is 0 or > 200)
        {
            return Fail<ProjectResponse>(ServiceError.Validation, "Tên dự án phải từ 1 đến 200 ký tự.");
        }

        if (code.Length is < 2 or > 10 || !code.All(char.IsAsciiLetterOrDigit))
        {
            return Fail<ProjectResponse>(ServiceError.Validation, "Mã dự án gồm 2 đến 10 chữ cái không dấu hoặc số.");
        }

        if (description?.Length > 4000)
        {
            return Fail<ProjectResponse>(ServiceError.Validation, "Mô tả tối đa 4000 ký tự.");
        }

        var project = new Project
        {
            OrganizationId = organizationId,
            Name = name,
            Code = code,
            Description = description,
            CreatedByUserId = userId,
        };
        db.Projects.Add(project);

        // Người tạo là Manager của dự án.
        db.ProjectMembers.Add(new ProjectMember
        {
            OrganizationId = organizationId,
            ProjectId = project.Id,
            UserId = userId,
            Role = ProjectRole.Manager,
        });

        // Ba cột Kanban mặc định.
        db.BoardColumns.AddRange(TaskService.DefaultColumns(organizationId, project.Id));

        audit.Add(organizationId, userId, "project.created", "project", project.Id);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsDuplicate(ex))
        {
            return Fail<ProjectResponse>(ServiceError.Conflict, "Mã dự án đã được dùng trong tổ chức.");
        }

        return ServiceResult<ProjectResponse>.Ok(ToResponse(project));
    }

    /// <summary>Owner và Admin thấy mọi dự án; Member chỉ thấy dự án mình tham gia.</summary>
    public async Task<ServiceResult<List<ProjectResponse>>> ListAsync(
        Guid userId, Guid organizationId, CancellationToken ct)
    {
        var orgRole = await GetOrganizationRoleAsync(userId, organizationId, ct);
        if (orgRole is null)
        {
            return Fail<List<ProjectResponse>>(ServiceError.NotFound, "Không tìm thấy tổ chức.");
        }

        var query = db.Projects.AsNoTracking().Where(x => x.OrganizationId == organizationId);
        if (orgRole == OrganizationRole.Member)
        {
            query = query.Where(p => db.ProjectMembers.Any(m => m.ProjectId == p.Id && m.UserId == userId));
        }

        var projects = await query.OrderBy(x => x.Name).ToListAsync(ct);

        return ServiceResult<List<ProjectResponse>>.Ok(projects.Select(ToResponse).ToList());
    }

    public async Task<ServiceResult<ProjectResponse>> GetAsync(
        Guid userId, Guid organizationId, Guid projectId, CancellationToken ct)
    {
        var (project, _) = await FindAsync(userId, organizationId, projectId, ct);

        return project is null
            ? Fail<ProjectResponse>(ServiceError.NotFound, ProjectNotFound)
            : ServiceResult<ProjectResponse>.Ok(ToResponse(project));
    }

    public async Task<ServiceResult<ProjectResponse>> UpdateAsync(
        Guid userId, Guid organizationId, Guid projectId, UpdateProjectRequest request, CancellationToken ct)
    {
        var (project, canManage) = await FindAsync(userId, organizationId, projectId, ct);
        if (project is null)
        {
            return Fail<ProjectResponse>(ServiceError.NotFound, ProjectNotFound);
        }

        if (!canManage)
        {
            return Fail<ProjectResponse>(ServiceError.Forbidden, NoPermission);
        }

        var name = (request.Name ?? string.Empty).Trim();
        var description = request.Description?.Trim();
        var status = request.Status ?? project.Status;

        if (name.Length is 0 or > 200 || description?.Length > 4000 || !Enum.IsDefined(status))
        {
            return Fail<ProjectResponse>(ServiceError.Validation, "Dữ liệu dự án không hợp lệ.");
        }

        project.Name = name;
        project.Description = description;
        project.Status = status;
        audit.Add(organizationId, userId, "project.updated", "project", projectId, new { status = status.ToString() });
        await db.SaveChangesAsync(ct);

        return ServiceResult<ProjectResponse>.Ok(ToResponse(project));
    }

    public async Task<ServiceResult<List<ProjectMemberResponse>>> ListMembersAsync(
        Guid userId, Guid organizationId, Guid projectId, CancellationToken ct)
    {
        var (project, _) = await FindAsync(userId, organizationId, projectId, ct);
        if (project is null)
        {
            return Fail<List<ProjectMemberResponse>>(ServiceError.NotFound, ProjectNotFound);
        }

        var members = await (
            from member in db.ProjectMembers.AsNoTracking()
            join user in db.Users.AsNoTracking() on member.UserId equals user.Id
            where member.OrganizationId == organizationId && member.ProjectId == projectId
            orderby member.CreatedAt
            select new ProjectMemberResponse(user.Id, user.Email, user.FullName, member.Role))
            .ToListAsync(ct);

        return ServiceResult<List<ProjectMemberResponse>>.Ok(members);
    }

    /// <summary>Thêm thành viên hoặc đổi vai trò nếu đã có.</summary>
    public async Task<ServiceResult<bool>> SetMemberAsync(
        Guid userId, Guid organizationId, Guid projectId, Guid targetUserId,
        SetProjectMemberRequest request, CancellationToken ct)
    {
        var role = request.Role ?? ProjectRole.Member;
        if (!Enum.IsDefined(role))
        {
            return Fail<bool>(ServiceError.Validation, "Vai trò phải là Manager hoặc Member.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Khóa dòng tổ chức, để không thêm vào dự án một người đang bị xóa khỏi tổ chức.
        await LockOrganizationAsync(organizationId, ct);

        var (project, canManage) = await FindAsync(userId, organizationId, projectId, ct);
        if (project is null)
        {
            return Fail<bool>(ServiceError.NotFound, ProjectNotFound);
        }

        if (!canManage)
        {
            return Fail<bool>(ServiceError.Forbidden, NoPermission);
        }

        if (await GetOrganizationRoleAsync(targetUserId, organizationId, ct) is null)
        {
            return Fail<bool>(ServiceError.NotFound, "Người này không phải thành viên của tổ chức.");
        }

        var member = await db.ProjectMembers
            .FirstOrDefaultAsync(x => x.ProjectId == projectId && x.UserId == targetUserId, ct);
        if (member is null)
        {
            db.ProjectMembers.Add(new ProjectMember
            {
                OrganizationId = organizationId,
                ProjectId = projectId,
                UserId = targetUserId,
                Role = role,
            });
        }
        else
        {
            member.Role = role;
        }

        audit.Add(organizationId, userId, "project.member_set", "project", projectId,
            new { targetUserId, role = role.ToString() });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return ServiceResult<bool>.Ok(true);
    }

    public async Task<ServiceResult<bool>> RemoveMemberAsync(
        Guid userId, Guid organizationId, Guid projectId, Guid targetUserId, CancellationToken ct)
    {
        var (project, canManage) = await FindAsync(userId, organizationId, projectId, ct);
        if (project is null)
        {
            return Fail<bool>(ServiceError.NotFound, ProjectNotFound);
        }

        if (!canManage)
        {
            return Fail<bool>(ServiceError.Forbidden, NoPermission);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var removed = await db.ProjectMembers
            .Where(x => x.OrganizationId == organizationId && x.ProjectId == projectId && x.UserId == targetUserId)
            .ExecuteDeleteAsync(ct);

        if (removed == 0)
        {
            return Fail<bool>(ServiceError.NotFound, "Không tìm thấy thành viên.");
        }

        audit.Add(organizationId, userId, "project.member_removed", "project", projectId, new { targetUserId });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return ServiceResult<bool>.Ok(true);
    }

    // Trả về dự án nếu người dùng được xem, kèm cờ được quản lý hay không.
    private async Task<(Project? Project, bool CanManage)> FindAsync(
        Guid userId, Guid organizationId, Guid projectId, CancellationToken ct)
    {
        var orgRole = await GetOrganizationRoleAsync(userId, organizationId, ct);
        if (orgRole is null)
        {
            return (null, false);
        }

        var project = await db.Projects
            .FirstOrDefaultAsync(x => x.Id == projectId && x.OrganizationId == organizationId, ct);
        if (project is null)
        {
            return (null, false);
        }

        if (orgRole != OrganizationRole.Member)
        {
            return (project, true);
        }

        var projectRole = await db.ProjectMembers
            .Where(x => x.ProjectId == projectId && x.UserId == userId)
            .Select(x => (ProjectRole?)x.Role)
            .FirstOrDefaultAsync(ct);

        return projectRole is null ? (null, false) : (project, projectRole == ProjectRole.Manager);
    }

    private async Task<OrganizationRole?> GetOrganizationRoleAsync(
        Guid userId, Guid organizationId, CancellationToken ct) =>
        await (
            from member in db.OrganizationMembers
            join organization in db.Organizations on member.OrganizationId equals organization.Id
            where member.OrganizationId == organizationId && member.UserId == userId
                && member.Status == MemberStatus.Active && organization.IsActive
            select (OrganizationRole?)member.Role)
        .FirstOrDefaultAsync(ct);

    private Task<int> LockOrganizationAsync(Guid organizationId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        return db.Organizations
            .Where(x => x.Id == organizationId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedAt, now), ct);
    }

    private static bool IsDuplicate(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private static ProjectResponse ToResponse(Project p) => new(p.Id, p.Name, p.Code, p.Description, p.Status);

    private static ServiceResult<T> Fail<T>(ServiceError error, string message) => ServiceResult<T>.Fail(error, message);
}
