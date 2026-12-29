namespace WorkSpace.Models;

/// <summary>Độ ưu tiên công việc. Lưu dạng chữ trong database.</summary>
public enum TaskPriority
{
    Low,
    Medium,
    High,
    Urgent,
}

/// <summary>Trạng thái nộp và duyệt của công việc.</summary>
public enum ReviewStatus
{
    None,
    Pending,
    Returned,
    Approved,
}

/// <summary>Cột trên bảng Kanban của một dự án.</summary>
public class BoardColumn : Entity, ITenantEntity
{
    public Guid OrganizationId { get; set; }

    public Guid ProjectId { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Thứ tự cột trên bảng, từ trái sang phải.</summary>
    public int Position { get; set; }

    /// <summary>Công việc nằm trong cột này được xem là hoàn thành.</summary>
    public bool IsDone { get; set; }
}

/// <summary>Công việc (bảng tasks). Đặt tên TaskItem để không trùng System.Threading.Tasks.Task.</summary>
public class TaskItem : Entity, ITenantEntity
{
    public Guid OrganizationId { get; set; }

    public Guid ProjectId { get; set; }

    public Guid ColumnId { get; set; }

    /// <summary>Có giá trị nếu đây là công việc con.</summary>
    public Guid? ParentTaskId { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public Guid? AssigneeUserId { get; set; }

    public Guid ReporterUserId { get; set; }

    public TaskPriority Priority { get; set; } = TaskPriority.Medium;

    public DateOnly? DueDate { get; set; }

    /// <summary>Thứ tự trong cột; dùng số thập phân để chèn giữa hai công việc.</summary>
    public decimal Position { get; set; }

    public DateTime? CompletedAt { get; set; }

    public ReviewStatus ReviewStatus { get; set; }

    public string? SubmissionNote { get; set; }

    public Guid? SubmittedByUserId { get; set; }

    public DateTime? SubmittedAt { get; set; }

    public string? ReturnReason { get; set; }

    /// <summary>Đầu việc trong biên bản AI đã tạo ra công việc này. Chưa có khóa ngoại (làm ở P4).</summary>
    public Guid? SourceActionItemId { get; set; }

    /// <summary>Tăng mỗi lần sửa, để phát hiện hai người cùng kéo thả.</summary>
    public int Version { get; set; }
}

/// <summary>Bình luận của công việc. Xóa mềm bằng DeletedAt.</summary>
public class TaskComment : Entity, ITenantEntity
{
    public Guid OrganizationId { get; set; }

    public Guid TaskId { get; set; }

    public Guid AuthorUserId { get; set; }

    public string Body { get; set; } = string.Empty;

    public DateTime? EditedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}

/// <summary>Lịch sử thay đổi của công việc.</summary>
public class TaskActivity : Entity, ITenantEntity
{
    public Guid OrganizationId { get; set; }

    public Guid TaskId { get; set; }

    public Guid ActorUserId { get; set; }

    public string Action { get; set; } = string.Empty;

    public string? ChangesJson { get; set; }
}
