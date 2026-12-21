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

    [HttpPost("/api/v1/invitations/accept")]
    public async Task<IActionResult> Accept(AcceptInvitationRequest request, CancellationToken ct) =>
        ToActionResult(await organizations.AcceptAsync(User.GetUserId(), request, ct));
}
