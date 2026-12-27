using Microsoft.EntityFrameworkCore;
using WorkSpace.Data;
using WorkSpace.DTO;
using WorkSpace.Models;

namespace WorkSpace.Services;

/// <summary>Số liệu tổng hợp của một dự án, tính cả công việc con.</summary>
public class ReportService(AppDbContext db, TaskService tasks)
{
    public async Task<ServiceResult<ProjectReportResponse>> GetAsync(
        Guid userId, Guid organizationId, Guid projectId, CancellationToken ct)
    {
        if (!await tasks.CanViewAsync(userId, organizationId, projectId, ct))
        {
            return ServiceResult<ProjectReportResponse>.Fail(ServiceError.NotFound, "Không tìm thấy dự án.");
        }

        var items = await db.Tasks.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.ProjectId == projectId)
            .Select(x => new { x.ColumnId, x.Priority, x.AssigneeUserId, x.DueDate, x.CompletedAt })
            .ToListAsync(ct);

        var columns = await db.BoardColumns.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.ProjectId == projectId)
            .OrderBy(x => x.Position)
            .ToListAsync(ct);

        var ids = items.Where(x => x.AssigneeUserId != null).Select(x => x.AssigneeUserId!.Value).Distinct().ToList();
        var names = await db.Users.AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.FullName, ct);

        // Hạn là ngày theo giờ Việt Nam (UTC+7).
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        bool IsOverdue(DateOnly? due, DateTime? completedAt) => completedAt is null && due < today;

        var byAssignee = items
            .GroupBy(x => x.AssigneeUserId)
            .Select(g => new AssigneeCount(
                g.Key,
                g.Key is { } id && names.TryGetValue(id, out var name) ? name : "Chưa giao",
                g.Count(),
                g.Count(x => x.CompletedAt != null),
                g.Count(x => IsOverdue(x.DueDate, x.CompletedAt))))
            .OrderByDescending(x => x.Total)
            .ToList();

        return ServiceResult<ProjectReportResponse>.Ok(new ProjectReportResponse(
            items.Count,
            items.Count(x => x.CompletedAt != null),
            items.Count(x => IsOverdue(x.DueDate, x.CompletedAt)),
            columns.Select(c => new CountItem(c.Name, items.Count(x => x.ColumnId == c.Id))).ToList(),
            Enum.GetValues<TaskPriority>()
                .Select(p => new CountItem(p.ToString(), items.Count(x => x.Priority == p)))
                .ToList(),
            byAssignee));
    }
}
