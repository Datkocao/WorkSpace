using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using WorkSpace.Extensions;
using WorkSpace.Services;

namespace WorkSpace.Hubs;

/// <summary>Realtime cho bảng Kanban. Sự kiện chỉ mang Id, client tự tải lại qua REST.</summary>
[Authorize]
public class BoardHub(TaskService tasks) : Hub
{
    public static string Group(Guid projectId) => $"project:{projectId}";

    public async Task JoinProject(Guid organizationId, Guid projectId)
    {
        var allowed = await tasks.CanViewAsync(
            Context.User!.GetUserId(), organizationId, projectId, Context.ConnectionAborted);
        if (!allowed)
        {
            throw new HubException("Không tìm thấy dự án.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, Group(projectId), Context.ConnectionAborted);
    }

    public Task LeaveProject(Guid projectId) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, Group(projectId), Context.ConnectionAborted);
}
