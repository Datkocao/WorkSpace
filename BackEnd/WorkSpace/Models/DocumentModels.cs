namespace WorkSpace.Models;

/// <summary>Tệp (bảng files), dùng chung cho kho tài liệu, công việc và tin nhắn. Xóa mềm bằng DeletedAt.</summary>
public class FileRecord : Entity, ITenantEntity
{
    public Guid OrganizationId { get; set; }

    public Guid? ProjectId { get; set; }

    /// <summary>Chưa có khóa ngoại (làm ở P2).</summary>
    public Guid? FolderId { get; set; }

    public Guid? TaskId { get; set; }

    /// <summary>Chưa có khóa ngoại (làm ở P2).</summary>
    public Guid? MessageId { get; set; }

    public string FileName { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    public string StorageKey { get; set; } = string.Empty;

    public Guid UploadedByUserId { get; set; }

    public DateTime? DeletedAt { get; set; }
}
