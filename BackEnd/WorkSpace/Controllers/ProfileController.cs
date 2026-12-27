using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WorkSpace.DTO;
using WorkSpace.Extensions;
using WorkSpace.Services;

namespace WorkSpace.Controllers;

[Authorize]
[Route("api/v1/profile")]
public class ProfileController(ProfileService profiles) : ApiControllerBase
{
    [HttpPut]
    public async Task<IActionResult> Update(UpdateProfileRequest request, CancellationToken ct) =>
        ToActionResult(await profiles.UpdateAsync(User.GetUserId(), request, ct));

    [HttpPut("password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        var result = await profiles.ChangePasswordAsync(User.GetUserId(), request, ct);
        return result.Error is null ? NoContent() : ToActionResult(result);
    }
}
