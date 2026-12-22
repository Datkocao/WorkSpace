namespace WorkSpace.Models;

/// <summary>Trạng thái dự án. Lưu dạng chữ trong database.</summary>
public enum ProjectStatus
{
    Active,
    Archived,
}

/// <summary>Vai trò trong dự án. Lưu dạng chữ trong database.</summary>
public enum ProjectRole
{
    Manager,
    Member,
}

public class Project : Entity, ITenantEntity
{
    public Guid OrganizationId { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Mã ngắn, duy nhất trong tổ chức.</summary>
    public string Code { get; set; } = string.Empty;

    public string? Description { get; set; }

    public ProjectStatus Status { get; set; } = ProjectStatus.Active;

    public Guid CreatedByUserId { get; set; }
}

public class ProjectMember : Entity, ITenantEntity
{
    public Guid OrganizationId { get; set; }

    public Guid ProjectId { get; set; }

    public Guid UserId { get; set; }

    public ProjectRole Role { get; set; } = ProjectRole.Member;
}
