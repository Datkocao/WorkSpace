using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WorkSpace.DTO;
using WorkSpace.Extensions;
using static WorkSpace.Extensions.WebSecurityExtensions;
using WorkSpace.Services;

namespace WorkSpace.Controllers;

[Route("api/v1/auth")]
public class AuthController(AuthService auth, PasswordResetService passwordReset) : ApiControllerBase
{
    private const string RefreshCookie = "refresh_token";

    [EnableRateLimiting(AuthRateLimit)]
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken ct)
    {
        var result = await auth.RequestRegisterAsync(request, ct);
        return result.Error is null
            ? Ok(new { message = "Mã OTP đã được gửi đến email của bạn." })
            : ToActionResult(result);
    }

    [EnableRateLimiting(AuthRateLimit)]
    [HttpPost("register/verify")]
    public async Task<IActionResult> VerifyRegister(VerifyRegisterRequest request, CancellationToken ct) =>
        SignIn(await auth.VerifyRegisterAsync(request, ct), StatusCodes.Status201Created);

    [EnableRateLimiting(AuthRateLimit)]
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct) =>
        SignIn(await auth.LoginAsync(request, ct));

    [HttpGet("google")]
    public IActionResult GoogleConfig() => Ok(new { clientId = auth.GoogleClientId });

    [EnableRateLimiting(AuthRateLimit)]
    [HttpPost("google")]
    public async Task<IActionResult> Google(GoogleLoginRequest request, CancellationToken ct) =>
        SignIn(await auth.GoogleLoginAsync(request, ct));

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(CancellationToken ct) =>
        SignIn(await auth.RefreshAsync(ReadRefreshCookie(), ct));

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await auth.LogoutAsync(ReadRefreshCookie(), ct);
        Response.Cookies.Delete(RefreshCookie, CookieSettings());
        return NoContent();
    }

    [EnableRateLimiting(AuthRateLimit)]
    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request, CancellationToken ct)
    {
        await passwordReset.RequestAsync(request, ct);
        return Ok(new { message = "Nếu email đã đăng ký, mã OTP sẽ được gửi đến hộp thư." });
    }

    [EnableRateLimiting(AuthRateLimit)]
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

    private RefreshRequest ReadRefreshCookie() => new(Request.Cookies[RefreshCookie] ?? string.Empty);

    private IActionResult SignIn(ServiceResult<AuthResponse> result, int successStatus = StatusCodes.Status200OK)
    {
        if (result.Value is { } session)
        {
            var options = CookieSettings();
            options.Expires = session.RefreshTokenExpiresAt;
            Response.Cookies.Append(RefreshCookie, session.RefreshToken, options);
        }

        return ToActionResult(result, successStatus);
    }

    // Path hẹp: trình duyệt chỉ gửi cookie cho các API xác thực.
    private static CookieOptions CookieSettings() => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/api/v1/auth",
    };
}
