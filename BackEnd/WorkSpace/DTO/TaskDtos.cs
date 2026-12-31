using WorkSpace.Models;

namespace WorkSpace.DTO;

public record ColumnResponse(Guid Id, string Name, int Position, bool IsDone, List<TaskResponse> Tasks);

public record TaskResponse(
    Guid Id, Guid ColumnId, Guid? ParentTaskId, string Title, string? Description,
    Guid? AssigneeUserId, Guid ReporterUserId, TaskPriority Priority, DateOnly? DueDate,
    decimal Position, DateTime? CompletedAt, int Version,
    ReviewStatus ReviewStatus, string? SubmissionNote, Guid? SubmittedByUserId, DateTime? SubmittedAt,
    string? ReturnReason);

public record SubmitTaskRequest(string? Note, int Version);

public record ReviewTaskRequest(string? Reason, int Version);

public record CreateTaskRequest(
    Guid ColumnId, Guid? ParentTaskId, string Title, string? Description,
    Guid? AssigneeUserId, TaskPriority? Priority, DateOnly? DueDate);

/// <summary>Ghi đè toàn bộ các trường; Version là số đang thấy trên màn hình.</summary>
public record UpdateTaskRequest(
    string Title, string? Description, Guid? AssigneeUserId, TaskPriority? Priority, DateOnly? DueDate, int Version);

/// <summary>AfterTaskId bỏ trống thì đưa lên đầu cột.</summary>
public record ColumnNameRequest(string Name);

public record ReorderColumnsRequest(List<Guid> ColumnIds);

public record MoveTaskRequest(Guid ColumnId, Guid? AfterTaskId, int Version);

public record CommentRequest(string Body);

public record CommentResponse(
    Guid Id, Guid AuthorUserId, string AuthorName, string Body, DateTime CreatedAt, DateTime? EditedAt);

public record ActivityResponse(Guid Id, Guid ActorUserId, string ActorName, string Action, string? ChangesJson, DateTime CreatedAt);
