using System.Text.Json.Serialization;

namespace WorkSpace.DTO;

public record RegisterRequest(string Email, string Password, string FullName);

public record VerifyRegisterRequest(string Email, string Password, string FullName, string Otp);

public record LoginRequest(string Email, string Password);

public record RefreshRequest(string RefreshToken);

public record UserResponse(Guid Id, string Email, string FullName, string UiLanguage, string SpokenLanguage,
    string? AvatarUrl, bool HasPassword);

public record GoogleLoginRequest(string Credential);

public record AuthResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAt,
    // Không trả trong JSON: AuthController gửi bằng cookie HttpOnly.
    [property: JsonIgnore] string RefreshToken,
    DateTime RefreshTokenExpiresAt,
    UserResponse User);

public record ForgotPasswordRequest(string Email);

public record ResetPasswordRequest(string Email, string Otp, string NewPassword);
