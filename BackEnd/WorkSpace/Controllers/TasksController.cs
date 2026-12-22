using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WorkSpace.DTO;
using WorkSpace.Extensions;
using WorkSpace.Models;
using WorkSpace.Services;

namespace WorkSpace.Controllers;

[Authorize]
[Route("api/v1/organizations/{organizationId:guid}/projects/{projectId:guid}")]
public class TasksController(TaskService tasks) : ApiControllerBase
{
    [HttpGet("board")]
    public async Task<IActionResult> Board(
        Guid organizationId, Guid projectId, [FromQuery] string? q, [FromQuery] Guid? assigneeId,
        [FromQuery] TaskPriority? priority, [FromQuery] DateOnly? dueBefore, CancellationToken ct) =>
        ToActionResult(await tasks.GetBoardAsync(
            User.GetUserId(), organizationId, projectId, q, assigneeId, priority, dueBefore, ct));

    [HttpPost("tasks")]
    public async Task<IActionResult> Create(
        Guid organizationId, Guid projectId, CreateTaskRequest request, CancellationToken ct) =>
        ToActionResult(
            await tasks.CreateAsync(User.GetUserId(), organizationId, projectId, request, ct),
            StatusCodes.Status201Created);

    [HttpGet("tasks/{taskId:guid}")]
    public async Task<IActionResult> Get(Guid organizationId, Guid projectId, Guid taskId, CancellationToken ct) =>
        ToActionResult(await tasks.GetAsync(User.GetUserId(), organizationId, projectId, taskId, ct));

    [HttpPut("tasks/{taskId:guid}")]
    public async Task<IActionResult> Update(
        Guid organizationId, Guid projectId, Guid taskId, UpdateTaskRequest request, CancellationToken ct) =>
        ToActionResult(await tasks.UpdateAsync(User.GetUserId(), organizationId, projectId, taskId, request, ct));

    [HttpPut("tasks/{taskId:guid}/move")]
    public async Task<IActionResult> Move(
        Guid organizationId, Guid projectId, Guid taskId, MoveTaskRequest request, CancellationToken ct) =>
        ToActionResult(await tasks.MoveAsync(User.GetUserId(), organizationId, projectId, taskId, request, ct));

    [HttpDelete("tasks/{taskId:guid}")]
    public async Task<IActionResult> Delete(Guid organizationId, Guid projectId, Guid taskId, CancellationToken ct)
    {
        var result = await tasks.DeleteAsync(User.GetUserId(), organizationId, projectId, taskId, ct);
        return result.Error is null ? NoContent() : ToActionResult(result);
    }

    [HttpGet("tasks/{taskId:guid}/comments")]
    public async Task<IActionResult> ListComments(
        Guid organizationId, Guid projectId, Guid taskId, CancellationToken ct) =>
        ToActionResult(await tasks.ListCommentsAsync(User.GetUserId(), organizationId, projectId, taskId, ct));

    [HttpPost("tasks/{taskId:guid}/comments")]
    public async Task<IActionResult> AddComment(
        Guid organizationId, Guid projectId, Guid taskId, CommentRequest request, CancellationToken ct) =>
        ToActionResult(
            await tasks.AddCommentAsync(User.GetUserId(), organizationId, projectId, taskId, request, ct),
            StatusCodes.Status201Created);

    [HttpPut("tasks/{taskId:guid}/comments/{commentId:guid}")]
    public async Task<IActionResult> EditComment(
        Guid organizationId, Guid projectId, Guid taskId, Guid commentId, CommentRequest request, CancellationToken ct)
    {
        var result = await tasks.ChangeCommentAsync(
            User.GetUserId(), organizationId, projectId, taskId, commentId, request.Body, false, ct);
        return result.Error is null ? NoContent() : ToActionResult(result);
    }

    [HttpDelete("tasks/{taskId:guid}/comments/{commentId:guid}")]
    public async Task<IActionResult> DeleteComment(
        Guid organizationId, Guid projectId, Guid taskId, Guid commentId, CancellationToken ct)
    {
        var result = await tasks.ChangeCommentAsync(
            User.GetUserId(), organizationId, projectId, taskId, commentId, null, true, ct);
        return result.Error is null ? NoContent() : ToActionResult(result);
    }

    [HttpGet("tasks/{taskId:guid}/activities")]
    public async Task<IActionResult> ListActivities(
        Guid organizationId, Guid projectId, Guid taskId, CancellationToken ct) =>
        ToActionResult(await tasks.ListActivitiesAsync(User.GetUserId(), organizationId, projectId, taskId, ct));
}
