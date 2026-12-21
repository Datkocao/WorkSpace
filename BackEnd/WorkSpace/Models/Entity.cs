namespace WorkSpace.Models;

/// <summary>
/// Lớp cơ sở cho mọi thực thể: khóa Guid và dấu thời gian UTC.
/// Id do Npgsql tự sinh (dạng tăng dần) khi thêm bản ghi; CreatedAt và UpdatedAt do AppDbContext tự điền khi lưu.
/// Mọi giá trị DateTime phải là giờ UTC (DateTime.UtcNow).
/// </summary>
public abstract class Entity
{
    public Guid Id { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
