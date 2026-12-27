namespace WorkSpace.Models;

/// <summary>Nhật ký thao tác quan trọng. Chỉ thêm, không sửa hay xóa.</summary>
public class AuditLog : Entity
{
    /// <summary>Rỗng nếu là thao tác hệ thống hoặc trên tài khoản.</summary>
    public Guid? OrganizationId { get; set; }

    public Guid ActorUserId { get; set; }

    public string Action { get; set; } = string.Empty;

    public string EntityType { get; set; } = string.Empty;

    public Guid EntityId { get; set; }

    public string? DataJson { get; set; }

    public string? IpAddress { get; set; }
}
