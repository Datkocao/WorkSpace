using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using WorkSpace.Data;
using WorkSpace.DTO;
using WorkSpace.Hubs;
using WorkSpace.Models;

namespace WorkSpace.Services;

public class TaskService(AppDbContext db, IHubContext<BoardHub> hub, ILogger<TaskService> logger, IAuditService audit,
    EmailQueue emails, IConfiguration config)
{
    private const string ProjectNotFound = "Không tìm thấy dự án.";
    private const string TaskNotFound = "Không tìm thấy công việc.";
    private const string CommentNotFound = "Không tìm thấy bình luận.";
    private const string Stale = "Công việc đã được người khác sửa. Hãy tải lại.";

    private const string NeedApproval = "Công việc phải được nộp và Manager duyệt mới chuyển sang Hoàn thành.";

    private sealed record Access(bool CanManage);

    /// <summary>Ba cột mặc định của một dự án.</summary>
    public static IEnumerable<BoardColumn> DefaultColumns(Guid organizationId, Guid projectId) =>
        new[] { "Cần làm", "Đang làm", "Hoàn thành" }.Select((name, index) => new BoardColumn
        {
            OrganizationId = organizationId,
            ProjectId = projectId,
            Name = name,
            Position = index,
            IsDone = index == 2,
        });

    public async Task<bool> CanViewAsync(Guid userId, Guid organizationId, Guid projectId, CancellationToken ct) =>
        await GetAccessAsync(userId, organizationId, projectId, ct) is not null;

    public async Task<bool> CanManageAsync(Guid userId, Guid organizationId, Guid projectId, CancellationToken ct) =>
        (await GetAccessAsync(userId, organizationId, projectId, ct))?.CanManage == true;

    // ----- Bảng Kanban, tìm kiếm và lọc -----

    public async Task<ServiceResult<List<ColumnResponse>>> GetBoardAsync(
        Guid userId, Guid organizationId, Guid projectId,
        string? q, Guid? assigneeId, TaskPriority? priority, DateOnly? dueBefore, CancellationToken ct)
    {
        if (await GetAccessAsync(userId, organizationId, projectId, ct) is null)
        {
            return Fail<List<ColumnResponse>>(ServiceError.NotFound, ProjectNotFound);
        }

        await EnsureColumnsAsync(organizationId, projectId, ct);

        var columns = await db.BoardColumns.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.ProjectId == projectId)
            .OrderBy(x => x.Position)
            .ToListAsync(ct);

        var query = db.Tasks.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.ProjectId == projectId);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var text = q.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
            var pattern = $"%{text}%";
            query = query.Where(x => EF.Functions.ILike(x.Title, pattern, "\\")
                || (x.Description != null && EF.Functions.ILike(x.Description, pattern, "\\")));
        }

        if (assigneeId is not null) query = query.Where(x => x.AssigneeUserId == assigneeId);
        if (priority is not null) query = query.Where(x => x.Priority == priority);
        if (dueBefore is not null) query = query.Where(x => x.DueDate != null && x.DueDate <= dueBefore);

        var tasks = await query.OrderBy(x => x.Position).ThenBy(x => x.CreatedAt).ToListAsync(ct);

        return ServiceResult<List<ColumnResponse>>.Ok(columns
            .Select(c => new ColumnResponse(c.Id, c.Name, c.Position, c.IsDone,
                tasks.Where(t => t.ColumnId == c.Id).Select(ToResponse).ToList()))
            .ToList());
    }

    // ----- Công việc -----

    public async Task<ServiceResult<TaskResponse>> CreateAsync(
        Guid userId, Guid organizationId, Guid projectId, CreateTaskRequest request, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockProjectAsync(organizationId, projectId, ct);

        if (await GetAccessAsync(userId, organizationId, projectId, ct) is null)
        {
            return Fail<TaskResponse>(ServiceError.NotFound, ProjectNotFound);
        }

        var priority = request.Priority ?? TaskPriority.Medium;
        var error = await ValidateAsync(
            organizationId, projectId, request.Title, request.Description, request.AssigneeUserId, priority, ct);
        if (error is not null)
        {
            return Fail<TaskResponse>(ServiceError.Validation, error);
        }

        var column = await FindColumnAsync(organizationId, projectId, request.ColumnId, ct);
        if (column is null)
        {
            return Fail<TaskResponse>(ServiceError.NotFound, "Không tìm thấy cột.");
        }

        // Công việc con chỉ một cấp.
        if (request.ParentTaskId is not null && !await db.Tasks.AnyAsync(x => x.Id == request.ParentTaskId
                && x.OrganizationId == organizationId && x.ProjectId == projectId && x.ParentTaskId == null, ct))
        {
            return Fail<TaskResponse>(ServiceError.Validation, "Công việc cha không hợp lệ.");
        }

        if (column.IsDone)
        {
            return Fail<TaskResponse>(ServiceError.Validation, NeedApproval);
        }

        var last = await db.Tasks
            .Where(x => x.OrganizationId == organizationId && x.ColumnId == column.Id)
            .MaxAsync(x => (decimal?)x.Position, ct) ?? 0;

        var task = new TaskItem
        {
            OrganizationId = organizationId,
            ProjectId = projectId,
            ColumnId = column.Id,
            ParentTaskId = request.ParentTaskId,
            Title = request.Title.Trim(),
            Description = request.Description?.Trim(),
            AssigneeUserId = request.AssigneeUserId,
            ReporterUserId = userId,
            Priority = priority,
            DueDate = request.DueDate,
            Position = last + 1,
        };
        db.Tasks.Add(task);
        AddActivity(task, userId, "created", null);
        var mail = await AddNoticesAsync(task, userId, "task.assigned", [task.AssigneeUserId], ct);

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        Send(mail);
        await NotifyAsync(projectId, "task.created", task.Id);

        return ServiceResult<TaskResponse>.Ok(ToResponse(task));
    }

    public async Task<ServiceResult<TaskResponse>> GetAsync(
        Guid userId, Guid organizationId, Guid projectId, Guid taskId, CancellationToken ct)
    {
        var (_, task) = await FindTaskAsync(userId, organizationId, projectId, taskId, ct);

        return task is null
            ? Fail<TaskResponse>(ServiceError.NotFound, TaskNotFound)
            : ServiceResult<TaskResponse>.Ok(ToResponse(task));
    }

    public async Task<ServiceResult<TaskResponse>> UpdateAsync(
        Guid userId, Guid organizationId, Guid projectId, Guid taskId, UpdateTaskRequest request, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockProjectAsync(organizationId, projectId, ct);

        var (_, task) = await FindTaskAsync(userId, organizationId, projectId, taskId, ct);
        if (task is null)
        {
            return Fail<TaskResponse>(ServiceError.NotFound, TaskNotFound);
        }

        if (task.Version != request.Version)
        {
            return Fail<TaskResponse>(ServiceError.Conflict, Stale);
        }

        var priority = request.Priority ?? task.Priority;
        // Người được giao cũ có thể đã rời dự án: chỉ kiểm tra khi đổi người.
        var newAssignee = request.AssigneeUserId == task.AssigneeUserId ? null : request.AssigneeUserId;
        var error = await ValidateAsync(
            organizationId, projectId, request.Title, request.Description, newAssignee, priority, ct);
        if (error is not null)
        {
            return Fail<TaskResponse>(ServiceError.Validation, error);
        }

        var before = Snapshot(task);
        task.Title = request.Title.Trim();
        task.Description = request.Description?.Trim();
        // Đổi người làm thì bài đã nộp của người cũ không còn chờ duyệt.
        if (task.AssigneeUserId != request.AssigneeUserId && task.CompletedAt is null)
        {
            ClearSubmission(task);
        }

        task.AssigneeUserId = request.AssigneeUserId;
        task.Priority = priority;
        task.DueDate = request.DueDate;
        task.Version++;
        AddActivity(task, userId, "updated", new { before, after = Snapshot(task) });
        var mail = await AddNoticesAsync(task, userId, "task.assigned", [newAssignee], ct);

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        Send(mail);
        await NotifyAsync(projectId, "task.updated", task.Id);

        return ServiceResult<TaskResponse>.Ok(ToResponse(task));
    }

    public async Task<ServiceResult<TaskResponse>> MoveAsync(
        Guid userId, Guid organizationId, Guid projectId, Guid taskId, MoveTaskRequest request, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Mọi thao tác ghi công việc đều khóa dự án, nên kiểm tra Version bên dưới là an toàn.
        await LockProjectAsync(organizationId, projectId, ct);

        var (_, task) = await FindTaskAsync(userId, organizationId, projectId, taskId, ct);
        if (task is null)
        {
            return Fail<TaskResponse>(ServiceError.NotFound, TaskNotFound);
        }

        if (task.Version != request.Version)
        {
            return Fail<TaskResponse>(ServiceError.Conflict, Stale);
        }

        var column = await FindColumnAsync(organizationId, projectId, request.ColumnId, ct);
        if (column is null)
        {
            return Fail<TaskResponse>(ServiceError.NotFound, "Không tìm thấy cột.");
        }

        if (column.IsDone && task.CompletedAt is null)
        {
            return Fail<TaskResponse>(ServiceError.Conflict, NeedApproval);
        }

        var others = await db.Tasks
            .Where(x => x.OrganizationId == organizationId && x.ColumnId == column.Id && x.Id != taskId)
            .OrderBy(x => x.Position).ThenBy(x => x.CreatedAt)
            .ToListAsync(ct);

        var index = 0;
        if (request.AfterTaskId is not null)
        {
            index = others.FindIndex(x => x.Id == request.AfterTaskId) + 1;
            if (index == 0)
            {
                return Fail<TaskResponse>(ServiceError.Conflict, "Vị trí đã thay đổi. Hãy tải lại.");
            }
        }

        var fromColumnId = task.ColumnId;
        others.Insert(index, task);
        for (var i = 0; i < others.Count; i++)
        {
            others[i].Position = i + 1;
        }

        task.ColumnId = column.Id;
        // Mở lại việc đã xong thì phải nộp và duyệt lại.
        if (!column.IsDone && task.CompletedAt is not null)
        {
            task.CompletedAt = null;
            ClearSubmission(task);
        }

        task.Version++;
        AddActivity(task, userId, "moved", new { fromColumnId, toColumnId = column.Id });

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await NotifyAsync(projectId, "task.moved", task.Id);

        return ServiceResult<TaskResponse>.Ok(ToResponse(task));
    }

    /// <summary>Người tạo hoặc người quản lý dự án được xóa. Công việc con bị xóa theo.</summary>
    public async Task<ServiceResult<bool>> DeleteAsync(
        Guid userId, Guid organizationId, Guid projectId, Guid taskId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockProjectAsync(organizationId, projectId, ct);

        var (access, task) = await FindTaskAsync(userId, organizationId, projectId, taskId, ct);
        if (task is null)
        {
            return Fail<bool>(ServiceError.NotFound, TaskNotFound);
        }

        if (!access!.CanManage && task.ReporterUserId != userId)
        {
            return Fail<bool>(ServiceError.Forbidden, "Chỉ người tạo hoặc người quản lý dự án được xóa.");
        }

        await db.Tasks
            .Where(x => x.OrganizationId == organizationId && (x.Id == taskId || x.ParentTaskId == taskId))
            .ExecuteDeleteAsync(ct);
        audit.Add(organizationId, userId, "task.deleted", "task", taskId, new { task.Title });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await NotifyAsync(projectId, "task.deleted", taskId);

        return ServiceResult<bool>.Ok(true);
    }

    // ----- Quản lý cột (UC-15): chỉ Manager của dự án -----

    private const int MaxColumns = 10;

    public Task<ServiceResult<bool>> AddColumnAsync(
        Guid userId, Guid organizationId, Guid projectId, ColumnNameRequest request, CancellationToken ct) =>
        ChangeColumnsAsync(userId, organizationId, projectId, columns =>
        {
            var name = request.Name?.Trim() ?? string.Empty;
            if (name.Length is 0 or > 100) return Task.FromResult<string?>("Tên cột phải từ 1 đến 100 ký tự.");
            if (columns.Count >= MaxColumns) return Task.FromResult<string?>($"Tối đa {MaxColumns} cột.");

            var column = new BoardColumn { OrganizationId = organizationId, ProjectId = projectId, Name = name };
            var done = columns.FindIndex(x => x.IsDone);
            columns.Insert(done < 0 ? columns.Count : done, column);
            db.BoardColumns.Add(column);
            return Task.FromResult<string?>(null);
        }, ct);

    public Task<ServiceResult<bool>> RenameColumnAsync(
        Guid userId, Guid organizationId, Guid projectId, Guid columnId, ColumnNameRequest request,
        CancellationToken ct) =>
        ChangeColumnsAsync(userId, organizationId, projectId, columns =>
        {
            var name = request.Name?.Trim() ?? string.Empty;
            var column = columns.FirstOrDefault(x => x.Id == columnId);
            if (column is null) return Task.FromResult<string?>("Không tìm thấy cột.");
            if (name.Length is 0 or > 100) return Task.FromResult<string?>("Tên cột phải từ 1 đến 100 ký tự.");

            column.Name = name;
            return Task.FromResult<string?>(null);
        }, ct);

    /// <summary>columnIds gồm đúng các cột chưa hoàn thành, theo thứ tự mới.</summary>
    public Task<ServiceResult<bool>> ReorderColumnsAsync(
        Guid userId, Guid organizationId, Guid projectId, ReorderColumnsRequest request, CancellationToken ct) =>
        ChangeColumnsAsync(userId, organizationId, projectId, columns =>
        {
            var ids = request.ColumnIds ?? [];
            var working = columns.Where(x => !x.IsDone).ToList();
            if (ids.Distinct().Count() != working.Count || ids.Count != working.Count
                || working.Any(x => !ids.Contains(x.Id)))
            {
                return Task.FromResult<string?>("Danh sách cột đã thay đổi, hãy tải lại.");
            }

            var done = columns.Where(x => x.IsDone).ToList();
            columns.Clear();
            columns.AddRange(ids.Select(id => working.First(x => x.Id == id)));
            columns.AddRange(done);
            return Task.FromResult<string?>(null);
        }, ct);

    /// <summary>Cột còn việc thì phải chọn cột đích (không được là cột Hoàn thành, để không bỏ qua bước duyệt).</summary>
    public Task<ServiceResult<bool>> DeleteColumnAsync(
        Guid userId, Guid organizationId, Guid projectId, Guid columnId, Guid? moveTo, CancellationToken ct) =>
        ChangeColumnsAsync(userId, organizationId, projectId, async columns =>
        {
            var column = columns.FirstOrDefault(x => x.Id == columnId);
            if (column is null) return "Không tìm thấy cột.";
            if (column.IsDone) return "Không xóa được cột Hoàn thành.";
            if (columns.Count(x => !x.IsDone) <= 1) return "Phải còn ít nhất một cột chưa hoàn thành.";

            var tasks = await db.Tasks
                .Where(x => x.OrganizationId == organizationId && x.ColumnId == columnId)
                .OrderBy(x => x.Position)
                .ToListAsync(ct);
            if (tasks.Count > 0)
            {
                var target = columns.FirstOrDefault(x => x.Id == moveTo && x.Id != columnId && !x.IsDone);
                if (target is null) return "Hãy chọn cột để chuyển công việc sang.";

                var last = await db.Tasks
                    .Where(x => x.OrganizationId == organizationId && x.ColumnId == target.Id)
                    .MaxAsync(x => (decimal?)x.Position, ct) ?? 0;
                foreach (var task in tasks)
                {
                    task.ColumnId = target.Id;
                    task.Position = ++last;
                    task.Version++;
                }

                // Chuyển việc đi trước rồi mới xóa cột (khóa ngoại).
                await db.SaveChangesAsync(ct);
            }

            columns.Remove(column);
            db.BoardColumns.Remove(column);
            return null;
        }, ct);

    private async Task<ServiceResult<bool>> ChangeColumnsAsync(
        Guid userId, Guid organizationId, Guid projectId, Func<List<BoardColumn>, Task<string?>> change,
        CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockProjectAsync(organizationId, projectId, ct);

        if (await GetAccessAsync(userId, organizationId, projectId, ct) is null)
        {
            return Fail<bool>(ServiceError.NotFound, ProjectNotFound);
        }

        if (!await db.ProjectMembers.AnyAsync(x => x.OrganizationId == organizationId && x.ProjectId == projectId
                && x.UserId == userId && x.Role == ProjectRole.Manager, ct))
        {
            return Fail<bool>(ServiceError.Forbidden, "Chỉ Manager của dự án được quản lý cột.");
        }

        var columns = await db.BoardColumns
            .Where(x => x.OrganizationId == organizationId && x.ProjectId == projectId)
            .OrderBy(x => x.Position)
            .ToListAsync(ct);
        if (await change(columns) is { } error)
        {
            return Fail<bool>(ServiceError.Validation, error);
        }

        for (var i = 0; i < columns.Count; i++) columns[i].Position = i;

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        // Bảng nghe sự kiện này và tải lại.
        await NotifyAsync(projectId, "task.moved", Guid.Empty);

        return ServiceResult<bool>.Ok(true);
    }

    // ----- Nộp và duyệt -----

    public async Task<ServiceResult<TaskResponse>> SubmitAsync(
        Guid userId, Guid organizationId, Guid projectId, Guid taskId, SubmitTaskRequest request, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockProjectAsync(organizationId, projectId, ct);

        var (_, task) = await FindTaskAsync(userId, organizationId, projectId, taskId, ct);
        if (task is null) return Fail<TaskResponse>(ServiceError.NotFound, TaskNotFound);
        if (task.Version != request.Version) return Fail<TaskResponse>(ServiceError.Conflict, Stale);
        if (task.AssigneeUserId is not null && task.AssigneeUserId != userId)
        {
            return Fail<TaskResponse>(ServiceError.Forbidden, "Chỉ người được giao mới được nộp.");
        }

        if (task.CompletedAt is not null || task.ReviewStatus == ReviewStatus.Pending)
        {
            return Fail<TaskResponse>(ServiceError.Conflict, "Công việc đang chờ duyệt hoặc đã hoàn thành.");
        }

        var note = request.Note?.Trim();
        if (note?.Length > 2000) return Fail<TaskResponse>(ServiceError.Validation, "Ghi chú tối đa 2000 ký tự.");
        if (string.IsNullOrEmpty(note) && !await db.Files.AnyAsync(x => x.OrganizationId == organizationId
                && x.TaskId == taskId && x.UploadedByUserId == userId && x.DeletedAt == null, ct))
        {
            return Fail<TaskResponse>(ServiceError.Validation, "Hãy đính kèm tệp hoặc viết ghi chú trước khi nộp.");
        }

        task.ReviewStatus = ReviewStatus.Pending;
        task.SubmissionNote = note;
        task.SubmittedByUserId = userId;
        task.SubmittedAt = DateTime.UtcNow;
        task.ReturnReason = null;
        task.Version++;
        AddActivity(task, userId, "submitted", new { note });

        var managers = await db.ProjectMembers
            .Where(x => x.OrganizationId == organizationId && x.ProjectId == projectId && x.Role == ProjectRole.Manager)
            .Select(x => (Guid?)x.UserId)
            .ToListAsync(ct);
        var mail = await AddNoticesAsync(task, userId, "task.submitted", managers, ct);

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        Send(mail);
        await NotifyAsync(projectId, "task.updated", task.Id);

        return ServiceResult<TaskResponse>.Ok(ToResponse(task));
    }

    /// <summary>Chỉ Manager của dự án. approve = false là trả lại, bắt buộc có lý do.</summary>
    public async Task<ServiceResult<TaskResponse>> ReviewAsync(
        Guid userId, Guid organizationId, Guid projectId, Guid taskId, ReviewTaskRequest request, bool approve,
        CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockProjectAsync(organizationId, projectId, ct);

        var (_, task) = await FindTaskAsync(userId, organizationId, projectId, taskId, ct);
        if (task is null) return Fail<TaskResponse>(ServiceError.NotFound, TaskNotFound);
        if (!await db.ProjectMembers.AnyAsync(x => x.OrganizationId == organizationId && x.ProjectId == projectId
                && x.UserId == userId && x.Role == ProjectRole.Manager, ct))
        {
            return Fail<TaskResponse>(ServiceError.Forbidden, "Chỉ Manager của dự án được duyệt.");
        }

        if (task.Version != request.Version) return Fail<TaskResponse>(ServiceError.Conflict, Stale);
        if (task.ReviewStatus != ReviewStatus.Pending)
        {
            return Fail<TaskResponse>(ServiceError.Conflict, "Công việc không ở trạng thái chờ duyệt.");
        }

        var reason = request.Reason?.Trim();
        if (!approve && (string.IsNullOrEmpty(reason) || reason.Length > 1000))
        {
            return Fail<TaskResponse>(ServiceError.Validation, "Lý do trả lại phải từ 1 đến 1000 ký tự.");
        }

        var columns = await db.BoardColumns
            .Where(x => x.OrganizationId == organizationId && x.ProjectId == projectId)
            .OrderBy(x => x.Position)
            .ToListAsync(ct);
        var working = columns.Where(x => !x.IsDone).ToList();
        var column = approve ? columns.FirstOrDefault(x => x.IsDone) : working.Skip(1).FirstOrDefault() ?? working.FirstOrDefault();
        if (column is null) return Fail<TaskResponse>(ServiceError.NotFound, "Không tìm thấy cột.");

        var last = await db.Tasks
            .Where(x => x.OrganizationId == organizationId && x.ColumnId == column.Id && x.Id != taskId)
            .MaxAsync(x => (decimal?)x.Position, ct) ?? 0;
        task.ColumnId = column.Id;
        task.Position = last + 1;
        task.ReviewStatus = approve ? ReviewStatus.Approved : ReviewStatus.Returned;
        task.ReturnReason = approve ? null : reason;
        task.CompletedAt = approve ? DateTime.UtcNow : null;
        task.Version++;
        AddActivity(task, userId, approve ? "approved" : "returned", new { reason = task.ReturnReason });
        var mail = await AddNoticesAsync(
            task, userId, approve ? "task.approved" : "task.returned", [task.SubmittedByUserId], ct);

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        Send(mail);
        await NotifyAsync(projectId, "task.moved", task.Id);

        return ServiceResult<TaskResponse>.Ok(ToResponse(task));
    }

    private static void ClearSubmission(TaskItem task)
    {
        task.ReviewStatus = ReviewStatus.None;
        task.SubmissionNote = null;
        task.SubmittedByUserId = null;
        task.SubmittedAt = null;
        task.ReturnReason = null;
    }

    // Thêm thông báo trong app (lưu cùng giao dịch). Trả về email cần gửi sau khi commit.
    private async Task<List<EmailMessage>> AddNoticesAsync(
        TaskItem task, Guid actorId, string kind, IEnumerable<Guid?> recipients, CancellationToken ct)
    {
        var ids = recipients.OfType<Guid>().Where(x => x != actorId).Distinct().ToList();
        if (ids.Count == 0) return [];

        var actor = await db.Users.Where(x => x.Id == actorId).Select(x => x.FullName).FirstAsync(ct);
        var data = JsonSerializer.Serialize(new
        {
            projectId = task.ProjectId,
            taskId = task.Id,
            title = task.Title,
            actorName = actor,
        });
        db.Notifications.AddRange(ids.Select(id => new Notification
        {
            OrganizationId = task.OrganizationId,
            UserId = id,
            Kind = kind,
            DataJson = data,
        }));

        // Chỉ gửi email khi giao việc và khi trả lại.
        if (kind is not ("task.assigned" or "task.returned")) return [];

        var frontendUrl = (config["Frontend:BaseUrl"] ?? "http://localhost:4200").TrimEnd('/');
        var link = $"{frontendUrl}/organizations/{task.OrganizationId}/projects/{task.ProjectId}?task={task.Id}";
        var (subject, line) = kind == "task.assigned"
            ? ("Bạn được giao việc", $"{actor} đã giao cho bạn công việc: {task.Title}")
            : ("Công việc bị trả lại", $"{actor} đã trả lại công việc: {task.Title}\nLý do: {task.ReturnReason}");
        var addresses = await db.Users.Where(x => ids.Contains(x.Id)).Select(x => x.Email).ToListAsync(ct);

        return addresses
            .Select(to => new EmailMessage(to, $"{subject} trên WorkSpace", $"{line}\nMở công việc:\n{link}\n"))
            .ToList();
    }

    private void Send(List<EmailMessage> mail) => mail.ForEach(emails.Enqueue);

    // ----- Bình luận và lịch sử -----

    public async Task<ServiceResult<List<CommentResponse>>> ListCommentsAsync(
        Guid userId, Guid organizationId, Guid projectId, Guid taskId, CancellationToken ct)
    {
        var (_, task) = await FindTaskAsync(userId, organizationId, projectId, taskId, ct);
        if (task is null)
        {
            return Fail<List<CommentResponse>>(ServiceError.NotFound, TaskNotFound);
        }

        var comments = await (
            from c in db.TaskComments.AsNoTracking()
            join u in db.Users.AsNoTracking() on c.AuthorUserId equals u.Id
            where c.OrganizationId == organizationId && c.TaskId == taskId && c.DeletedAt == null
            orderby c.CreatedAt
            select new CommentResponse(c.Id, u.Id, u.FullName, c.Body, c.CreatedAt, c.EditedAt))
            .ToListAsync(ct);

        return ServiceResult<List<CommentResponse>>.Ok(comments);
    }

    public async Task<ServiceResult<Guid>> AddCommentAsync(
        Guid userId, Guid organizationId, Guid projectId, Guid taskId, CommentRequest request, CancellationToken ct)
    {
        var (_, task) = await FindTaskAsync(userId, organizationId, projectId, taskId, ct);
        if (task is null)
        {
            return Fail<Guid>(ServiceError.NotFound, TaskNotFound);
        }

        var body = (request.Body ?? string.Empty).Trim();
        if (body.Length is 0 or > 4000)
        {
            return Fail<Guid>(ServiceError.Validation, "Bình luận phải từ 1 đến 4000 ký tự.");
        }

        var comment = new TaskComment
        {
            OrganizationId = organizationId,
            TaskId = taskId,
            AuthorUserId = userId,
            Body = body,
        };
        db.TaskComments.Add(comment);
        await db.SaveChangesAsync(ct);
        await NotifyAsync(projectId, "comment.changed", taskId);

        return ServiceResult<Guid>.Ok(comment.Id);
    }

    /// <summary>body = null nghĩa là xóa. Chỉ tác giả được sửa; tác giả hoặc người quản lý được xóa.</summary>
    public async Task<ServiceResult<bool>> ChangeCommentAsync(
        Guid userId, Guid organizationId, Guid projectId, Guid taskId, Guid commentId,
        string? body, bool delete, CancellationToken ct)
    {
        var (access, task) = await FindTaskAsync(userId, organizationId, projectId, taskId, ct);
        if (task is null)
        {
            return Fail<bool>(ServiceError.NotFound, TaskNotFound);
        }

        var comment = await db.TaskComments.FirstOrDefaultAsync(x => x.Id == commentId
            && x.OrganizationId == organizationId && x.TaskId == taskId && x.DeletedAt == null, ct);
        if (comment is null)
        {
            return Fail<bool>(ServiceError.NotFound, CommentNotFound);
        }

        if (comment.AuthorUserId != userId && !(delete && access!.CanManage))
        {
            return Fail<bool>(ServiceError.Forbidden, "Bạn không được sửa bình luận này.");
        }

        if (delete)
        {
            comment.DeletedAt = DateTime.UtcNow;
        }
        else
        {
            var text = (body ?? string.Empty).Trim();
            if (text.Length is 0 or > 4000)
            {
                return Fail<bool>(ServiceError.Validation, "Bình luận phải từ 1 đến 4000 ký tự.");
            }

            comment.Body = text;
            comment.EditedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct);
        await NotifyAsync(projectId, "comment.changed", taskId);

        return ServiceResult<bool>.Ok(true);
    }

    public async Task<ServiceResult<List<ActivityResponse>>> ListActivitiesAsync(
        Guid userId, Guid organizationId, Guid projectId, Guid taskId, CancellationToken ct)
    {
        var (_, task) = await FindTaskAsync(userId, organizationId, projectId, taskId, ct);
        if (task is null)
        {
            return Fail<List<ActivityResponse>>(ServiceError.NotFound, TaskNotFound);
        }

        var items = await (
            from a in db.TaskActivities.AsNoTracking()
            join u in db.Users.AsNoTracking() on a.ActorUserId equals u.Id
            where a.OrganizationId == organizationId && a.TaskId == taskId
            orderby a.CreatedAt descending
            select new ActivityResponse(a.Id, u.Id, u.FullName, a.Action, a.ChangesJson, a.CreatedAt))
            .ToListAsync(ct);

        return ServiceResult<List<ActivityResponse>>.Ok(items);
    }

    // ----- Dùng chung -----

    // null = không được xem. Owner/Admin và Manager của dự án được quản lý.
    private async Task<Access?> GetAccessAsync(Guid userId, Guid organizationId, Guid projectId, CancellationToken ct)
    {
        var orgRole = await GetOrganizationRoleAsync(userId, organizationId, ct);
        if (orgRole is null
            || !await db.Projects.AnyAsync(x => x.Id == projectId && x.OrganizationId == organizationId, ct))
        {
            return null;
        }

        if (orgRole != OrganizationRole.Member)
        {
            return new Access(true);
        }

        var role = await db.ProjectMembers
            .Where(x => x.OrganizationId == organizationId && x.ProjectId == projectId && x.UserId == userId)
            .Select(x => (ProjectRole?)x.Role)
            .FirstOrDefaultAsync(ct);

        return role is null ? null : new Access(role == ProjectRole.Manager);
    }

    private async Task<OrganizationRole?> GetOrganizationRoleAsync(Guid userId, Guid organizationId, CancellationToken ct) =>
        await (
            from member in db.OrganizationMembers
            join organization in db.Organizations on member.OrganizationId equals organization.Id
            where member.OrganizationId == organizationId && member.UserId == userId
                && member.Status == MemberStatus.Active && organization.IsActive
            select (OrganizationRole?)member.Role)
        .FirstOrDefaultAsync(ct);

    private async Task<(Access? Access, TaskItem? Task)> FindTaskAsync(
        Guid userId, Guid organizationId, Guid projectId, Guid taskId, CancellationToken ct)
    {
        var access = await GetAccessAsync(userId, organizationId, projectId, ct);
        if (access is null)
        {
            return (null, null);
        }

        var task = await db.Tasks.FirstOrDefaultAsync(
            x => x.Id == taskId && x.OrganizationId == organizationId && x.ProjectId == projectId, ct);

        return (access, task);
    }

    private Task<BoardColumn?> FindColumnAsync(Guid organizationId, Guid projectId, Guid columnId, CancellationToken ct) =>
        db.BoardColumns.FirstOrDefaultAsync(
            x => x.Id == columnId && x.OrganizationId == organizationId && x.ProjectId == projectId, ct);

    private async Task<string?> ValidateAsync(
        Guid organizationId, Guid projectId, string? title, string? description,
        Guid? assigneeId, TaskPriority priority, CancellationToken ct)
    {
        var length = (title ?? string.Empty).Trim().Length;
        if (length is 0 or > 300) return "Tiêu đề phải từ 1 đến 300 ký tự.";
        if (description?.Trim().Length > 10000) return "Mô tả tối đa 10000 ký tự.";
        if (!Enum.IsDefined(priority)) return "Độ ưu tiên không hợp lệ.";
        if (assigneeId is null) return null;

        // Người được giao phải xem được dự án.
        return await GetAccessAsync(assigneeId.Value, organizationId, projectId, ct) is null
            ? "Người được giao không thuộc dự án."
            : null;
    }

    // Dự án tạo trước khi có Kanban chưa có cột: bổ sung khi mở bảng.
    private async Task EnsureColumnsAsync(Guid organizationId, Guid projectId, CancellationToken ct)
    {
        if (await db.BoardColumns.AnyAsync(x => x.ProjectId == projectId, ct))
        {
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockProjectAsync(organizationId, projectId, ct);
        if (!await db.BoardColumns.AnyAsync(x => x.ProjectId == projectId, ct))
        {
            db.BoardColumns.AddRange(DefaultColumns(organizationId, projectId));
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    private Task<int> LockProjectAsync(Guid organizationId, Guid projectId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        return db.Projects
            .Where(x => x.Id == projectId && x.OrganizationId == organizationId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedAt, now), ct);
    }

    private void AddActivity(TaskItem task, Guid actorId, string action, object? changes) =>
        db.TaskActivities.Add(new TaskActivity
        {
            OrganizationId = task.OrganizationId,
            TaskId = task.Id,
            ActorUserId = actorId,
            Action = action,
            ChangesJson = changes is null ? null : JsonSerializer.Serialize(changes),
        });

    private static object Snapshot(TaskItem t) =>
        new { t.Title, t.Description, t.AssigneeUserId, Priority = t.Priority.ToString(), t.DueDate };

    // Lỗi realtime không được làm hỏng thao tác đã lưu.
    private async Task NotifyAsync(Guid projectId, string eventName, Guid taskId)
    {
        try
        {
            await hub.Clients.Group(BoardHub.Group(projectId)).SendAsync(eventName, new { projectId, taskId });
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Không gửi được sự kiện {EventName}", eventName);
        }
    }

    private static TaskResponse ToResponse(TaskItem t) => new(
        t.Id, t.ColumnId, t.ParentTaskId, t.Title, t.Description, t.AssigneeUserId, t.ReporterUserId,
        t.Priority, t.DueDate, t.Position, t.CompletedAt, t.Version,
        t.ReviewStatus, t.SubmissionNote, t.SubmittedByUserId, t.SubmittedAt, t.ReturnReason);

    private static ServiceResult<T> Fail<T>(ServiceError error, string message) => ServiceResult<T>.Fail(error, message);
}
