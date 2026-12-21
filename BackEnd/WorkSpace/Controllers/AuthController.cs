using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WorkSpace.DTO;
using WorkSpace.Extensions;
using WorkSpace.Services;

namespace WorkSpace.Controllers;

[Route("api/v1/auth")]
public class AuthController(AuthService auth, PasswordResetService passwordReset) : ApiControllerBase
{
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken ct) =>
        ToActionResult(await auth.RegisterAsync(request, ct), StatusCodes.Status201Created);

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct) =>
        ToActionResult(await auth.LoginAsync(request, ct));

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(RefreshRequest request, CancellationToken ct) =>
        ToActionResult(await auth.RefreshAsync(request, ct));

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(RefreshRequest request, CancellationToken ct)
    {
        await auth.LogoutAsync(request, ct);
        return NoContent();
    }

    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request, CancellationToken ct)
    {
        await passwordReset.RequestAsync(request, ct);
        return Ok(new { message = "Nếu email đã đăng ký, mã OTP sẽ được gửi đến hộp thư." });
    }

    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken ct)
    {
        var result = await passwordReset.ResetAsync(request, ct);
        return result.Error is null ? NoContent() : ToActionResult(result);
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> Me(CancellationToken ct) =>
        ToActionResult(await auth.GetCurrentUserAsync(User.GetUserId(), ct));
}
