using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WorkSpace.Extensions;
using WorkSpace.Services;

namespace WorkSpace.Controllers;

[Authorize]
[BlockArchivedProject]
[Route("api/v1/organizations/{organizationId:guid}/projects/{projectId:guid}/tasks/{taskId:guid}/attachments")]
public class AttachmentsController(AttachmentService attachments) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(Guid organizationId, Guid projectId, Guid taskId, CancellationToken ct) =>
        ToActionResult(await attachments.ListAsync(User.GetUserId(), organizationId, projectId, taskId, ct));

    [HttpPost]
    [RequestSizeLimit(AttachmentService.MaxBytes + 1024 * 1024)]
    public async Task<IActionResult> Upload(
        Guid organizationId, Guid projectId, Guid taskId, IFormFile file, CancellationToken ct) =>
        ToActionResult(
            await attachments.UploadAsync(User.GetUserId(), organizationId, projectId, taskId, file, ct),
            StatusCodes.Status201Created);

    [HttpGet("{fileId:guid}")]
    public async Task<IActionResult> Download(
        Guid organizationId, Guid projectId, Guid taskId, Guid fileId, CancellationToken ct)
    {
        var result = await attachments.DownloadAsync(User.GetUserId(), organizationId, projectId, taskId, fileId, ct);
        return result.Error is null
            ? File(result.Value!.Content, "application/octet-stream", result.Value.FileName)
            : ToActionResult(result);
    }

    [HttpDelete("{fileId:guid}")]
    public async Task<IActionResult> Delete(
        Guid organizationId, Guid projectId, Guid taskId, Guid fileId, CancellationToken ct)
    {
        var result = await attachments.DeleteAsync(User.GetUserId(), organizationId, projectId, taskId, fileId, ct);
        return result.Error is null ? NoContent() : ToActionResult(result);
    }
}
