using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WorkSpace.DTO;
using WorkSpace.Extensions;
using WorkSpace.Services;

namespace WorkSpace.Controllers;

[Authorize]
[Route("api/v1/organizations/{organizationId:guid}/projects")]
public class ProjectsController(ProjectService projects) : ApiControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create(Guid organizationId, CreateProjectRequest request, CancellationToken ct) =>
        ToActionResult(
            await projects.CreateAsync(User.GetUserId(), organizationId, request, ct),
            StatusCodes.Status201Created);

    [HttpGet]
    public async Task<IActionResult> List(Guid organizationId, CancellationToken ct) =>
        ToActionResult(await projects.ListAsync(User.GetUserId(), organizationId, ct));

    [HttpGet("{projectId:guid}")]
    public async Task<IActionResult> Get(Guid organizationId, Guid projectId, CancellationToken ct) =>
        ToActionResult(await projects.GetAsync(User.GetUserId(), organizationId, projectId, ct));

    [HttpPut("{projectId:guid}")]
    public async Task<IActionResult> Update(
        Guid organizationId, Guid projectId, UpdateProjectRequest request, CancellationToken ct) =>
        ToActionResult(await projects.UpdateAsync(User.GetUserId(), organizationId, projectId, request, ct));

    [HttpGet("{projectId:guid}/members")]
    public async Task<IActionResult> ListMembers(Guid organizationId, Guid projectId, CancellationToken ct) =>
        ToActionResult(await projects.ListMembersAsync(User.GetUserId(), organizationId, projectId, ct));

    [HttpPut("{projectId:guid}/members/{memberUserId:guid}")]
    public async Task<IActionResult> SetMember(
        Guid organizationId, Guid projectId, Guid memberUserId, SetProjectMemberRequest request, CancellationToken ct)
    {
        var result = await projects.SetMemberAsync(
            User.GetUserId(), organizationId, projectId, memberUserId, request, ct);
        return result.Error is null ? NoContent() : ToActionResult(result);
    }

    [HttpDelete("{projectId:guid}/members/{memberUserId:guid}")]
    public async Task<IActionResult> RemoveMember(
        Guid organizationId, Guid projectId, Guid memberUserId, CancellationToken ct)
    {
        var result = await projects.RemoveMemberAsync(
            User.GetUserId(), organizationId, projectId, memberUserId, ct);
        return result.Error is null ? NoContent() : ToActionResult(result);
    }
}
