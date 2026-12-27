using Microsoft.EntityFrameworkCore;
using WorkSpace.Data;
using WorkSpace.DTO;
using WorkSpace.Models;

namespace WorkSpace.Services;

/// <summary>Tệp đính kèm công việc. Quyền xem đi theo quyền xem công việc.</summary>
public class AttachmentService(AppDbContext db, TaskService tasks, IFileStorage storage, IAuditService audit)
{
    public const long MaxBytes = 10 * 1024 * 1024;

    private const string FileNotFound = "Không tìm thấy tệp.";

    public async Task<ServiceResult<List<AttachmentResponse>>> ListAsync(
        Guid userId, Guid organizationId, Guid projectId, Guid taskId, CancellationToken ct)
    {
        var task = await tasks.GetAsync(userId, organizationId, projectId, taskId, ct);
        if (task.Error is not null)
        {
            return ServiceResult<List<AttachmentResponse>>.Fail(task.Error.Value, task.Message!);
        }

        var files = await Query(organizationId, projectId, taskId)
            .AsNoTracking()
            .OrderBy(x => x.CreatedAt)
            .Select(x => new AttachmentResponse(x.Id, x.FileName, x.SizeBytes, x.UploadedByUserId, x.CreatedAt))
            .ToListAsync(ct);

        return ServiceResult<List<AttachmentResponse>>.Ok(files);
    }

    public async Task<ServiceResult<AttachmentResponse>> UploadAsync(
        Guid userId, Guid organizationId, Guid projectId, Guid taskId, IFormFile upload, CancellationToken ct)
    {
        var task = await tasks.GetAsync(userId, organizationId, projectId, taskId, ct);
        if (task.Error is not null)
        {
            return ServiceResult<AttachmentResponse>.Fail(task.Error.Value, task.Message!);
        }

        var name = Path.GetFileName(upload.FileName.Replace('\\', '/')).Trim();
        if (name.Length is 0 or > 255 || name.Any(char.IsControl))
        {
            return ServiceResult<AttachmentResponse>.Fail(ServiceError.Validation, "Tên tệp không hợp lệ.");
        }

        if (upload.Length is 0 or > MaxBytes)
        {
            return ServiceResult<AttachmentResponse>.Fail(ServiceError.Validation, "Tệp phải có dung lượng từ 1 byte đến 10 MB.");
        }

        var file = new FileRecord
        {
            OrganizationId = organizationId,
            ProjectId = projectId,
            TaskId = taskId,
            FileName = name,
            ContentType = "application/octet-stream",
            SizeBytes = upload.Length,
            StorageKey = Guid.NewGuid().ToString("N"),
            UploadedByUserId = userId,
        };

        await using (var stream = upload.OpenReadStream())
        {
            await storage.SaveAsync(file.StorageKey, stream, ct);
        }

        try
        {
            db.Files.Add(file);
            audit.Add(organizationId, userId, "file.uploaded", "file", file.Id, new { taskId, name });
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            storage.Delete(file.StorageKey);
            throw;
        }

        return ServiceResult<AttachmentResponse>.Ok(
            new AttachmentResponse(file.Id, file.FileName, file.SizeBytes, file.UploadedByUserId, file.CreatedAt));
    }

    public async Task<ServiceResult<FileDownload>> DownloadAsync(
        Guid userId, Guid organizationId, Guid projectId, Guid taskId, Guid fileId, CancellationToken ct)
    {
        var task = await tasks.GetAsync(userId, organizationId, projectId, taskId, ct);
        if (task.Error is not null)
        {
            return ServiceResult<FileDownload>.Fail(task.Error.Value, task.Message!);
        }

        var file = await Query(organizationId, projectId, taskId).FirstOrDefaultAsync(x => x.Id == fileId, ct);
        var content = file is null ? null : storage.OpenRead(file.StorageKey);

        return content is null
            ? ServiceResult<FileDownload>.Fail(ServiceError.NotFound, FileNotFound)
            : ServiceResult<FileDownload>.Ok(new FileDownload(content, file!.FileName));
    }

    /// <summary>Người tải lên hoặc người quản lý dự án được xóa (xóa mềm).</summary>
    public async Task<ServiceResult<bool>> DeleteAsync(
        Guid userId, Guid organizationId, Guid projectId, Guid taskId, Guid fileId, CancellationToken ct)
    {
        var task = await tasks.GetAsync(userId, organizationId, projectId, taskId, ct);
        if (task.Error is not null)
        {
            return ServiceResult<bool>.Fail(task.Error.Value, task.Message!);
        }

        var file = await Query(organizationId, projectId, taskId).FirstOrDefaultAsync(x => x.Id == fileId, ct);
        if (file is null)
        {
            return ServiceResult<bool>.Fail(ServiceError.NotFound, FileNotFound);
        }

        if (file.UploadedByUserId != userId && !await tasks.CanManageAsync(userId, organizationId, projectId, ct))
        {
            return ServiceResult<bool>.Fail(ServiceError.Forbidden, "Chỉ người tải lên hoặc người quản lý dự án được xóa.");
        }

        file.DeletedAt = DateTime.UtcNow;
        audit.Add(organizationId, userId, "file.deleted", "file", file.Id, new { taskId, file.FileName });
        await db.SaveChangesAsync(ct);

        return ServiceResult<bool>.Ok(true);
    }

    private IQueryable<FileRecord> Query(Guid organizationId, Guid projectId, Guid taskId) =>
        db.Files.Where(x => x.OrganizationId == organizationId && x.ProjectId == projectId
            && x.TaskId == taskId && x.DeletedAt == null);
}
