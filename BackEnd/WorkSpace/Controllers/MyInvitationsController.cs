using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WorkSpace.Extensions;
using WorkSpace.Services;

namespace WorkSpace.Controllers;

[Authorize]
[Route("api/v1/me/invitations")]
public class MyInvitationsController(InvitationService invitations) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) =>
        Ok(await invitations.ListAsync(User.GetUserId(), ct));

    [HttpPost("{id:guid}/accept")]
    public Task<IActionResult> Accept(Guid id, CancellationToken ct) => Respond(id, true, ct);

    [HttpPost("{id:guid}/decline")]
    public Task<IActionResult> Decline(Guid id, CancellationToken ct) => Respond(id, false, ct);

    private async Task<IActionResult> Respond(Guid id, bool accept, CancellationToken ct)
    {
        var error = await invitations.RespondAsync(User.GetUserId(), id, accept, ct);
        return error is null ? NoContent() : Conflict(new { message = error });
    }
}
