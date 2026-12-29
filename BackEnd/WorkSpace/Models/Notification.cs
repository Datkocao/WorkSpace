namespace WorkSpace.Models;

/// <summary>Thông báo trong app (bảng notifications).</summary>
public class Notification : Entity, ITenantEntity
{
    public Guid OrganizationId { get; set; }

    public Guid UserId { get; set; }

    /// <summary>task.assigned, task.submitted, task.approved, task.returned.</summary>
    public string Kind { get; set; } = string.Empty;

    public string DataJson { get; set; } = "{}";

    public DateTime? ReadAt { get; set; }
}
