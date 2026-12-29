using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WorkSpace.DTO;
using WorkSpace.Extensions;
using WorkSpace.Services;

namespace WorkSpace.Controllers;

[Authorize]
[Route("api/v1/organizations")]
public class OrganizationsController(OrganizationService organizations) : ApiControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create(CreateOrganizationRequest request, CancellationToken ct) =>
        ToActionResult(await organizations.CreateAsync(User.GetUserId(), request, ct), StatusCodes.Status201Created);

    [HttpGet]
    public async Task<IActionResult> ListMine(CancellationToken ct) =>
        Ok(await organizations.ListMineAsync(User.GetUserId(), ct));

    [HttpGet("{organizationId:guid}/members")]
    public async Task<IActionResult> ListMembers(Guid organizationId, CancellationToken ct) =>
        ToActionResult(await organizations.ListMembersAsync(User.GetUserId(), organizationId, ct));

    [HttpPost("{organizationId:guid}/invitations")]
    public async Task<IActionResult> Invite(Guid organizationId, InviteMemberRequest request, CancellationToken ct) =>
        ToActionResult(
            await organizations.InviteAsync(User.GetUserId(), organizationId, request, ct),
            StatusCodes.Status201Created);

    [HttpPut("{organizationId:guid}/members/{memberUserId:guid}/role")]
    public async Task<IActionResult> ChangeRole(
        Guid organizationId, Guid memberUserId, ChangeRoleRequest request, CancellationToken ct) =>
        NoContentOrError(
            await organizations.ChangeRoleAsync(User.GetUserId(), organizationId, memberUserId, request, ct));

    [HttpDelete("{organizationId:guid}/members/{memberUserId:guid}")]
    public async Task<IActionResult> RemoveMember(Guid organizationId, Guid memberUserId, CancellationToken ct) =>
        NoContentOrError(await organizations.RemoveMemberAsync(User.GetUserId(), organizationId, memberUserId, ct));

    [HttpGet("{organizationId:guid}/invitations")]
    public async Task<IActionResult> ListInvitations(Guid organizationId, CancellationToken ct) =>
        ToActionResult(await organizations.ListInvitationsAsync(User.GetUserId(), organizationId, ct));

    [HttpDelete("{organizationId:guid}/invitations/{invitationId:guid}")]
    public async Task<IActionResult> RevokeInvitation(Guid organizationId, Guid invitationId, CancellationToken ct) =>
        NoContentOrError(
            await organizations.RevokeInvitationAsync(User.GetUserId(), organizationId, invitationId, ct));

    private IActionResult NoContentOrError(ServiceResult<bool> result) =>
        result.Error is null ? NoContent() : ToActionResult(result);

    [HttpPost("/api/v1/invitations/preview")]
    public async Task<IActionResult> Preview(AcceptInvitationRequest request, CancellationToken ct) =>
        ToActionResult(await organizations.PreviewAsync(User.GetUserId(), request, ct));

    [HttpPost("/api/v1/invitations/accept")]
    public async Task<IActionResult> Accept(AcceptInvitationRequest request, CancellationToken ct) =>
        ToActionResult(await organizations.AcceptAsync(User.GetUserId(), request, ct));
}
