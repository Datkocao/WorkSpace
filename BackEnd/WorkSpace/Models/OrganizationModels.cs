namespace WorkSpace.Models;

/// <summary>Vai trò trong tổ chức. Lưu dạng chữ trong database.</summary>
public enum OrganizationRole
{
    Owner,
    Admin,
    Member,
}

/// <summary>Trạng thái thành viên trong tổ chức. Lưu dạng chữ trong database.</summary>
public enum MemberStatus
{
    Active,
    Suspended,
}

/// <summary>Tổ chức (tenant). Id của tổ chức chính là OrganizationId ở các bảng nghiệp vụ.</summary>
public class Organization : Entity
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Mã định danh ngắn dùng trong đường dẫn, duy nhất toàn hệ thống.</summary>
    public string Slug { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public Guid CreatedByUserId { get; set; }
}

/// <summary>Người dùng là thành viên của một tổ chức.</summary>
public class OrganizationMember : Entity, ITenantEntity
{
    public Guid OrganizationId { get; set; }

    public Guid UserId { get; set; }

    public OrganizationRole Role { get; set; } = OrganizationRole.Member;

    public MemberStatus Status { get; set; } = MemberStatus.Active;

    public DateTime JoinedAt { get; set; }
}

/// <summary>Lời mời tham gia tổ chức qua email. Chỉ lưu bản băm của mã mời.</summary>
public class OrganizationInvitation : Entity, ITenantEntity
{
    public Guid OrganizationId { get; set; }

    public string Email { get; set; } = string.Empty;

    public OrganizationRole Role { get; set; } = OrganizationRole.Member;

    public string TokenHash { get; set; } = string.Empty;

    public Guid InvitedByUserId { get; set; }

    public DateTime ExpiresAt { get; set; }

    public DateTime? AcceptedAt { get; set; }

    public DateTime? RevokedAt { get; set; }
}
