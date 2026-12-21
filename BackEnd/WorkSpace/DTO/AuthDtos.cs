namespace WorkSpace.DTO;

public record RegisterRequest(string Email, string Password, string FullName);

public record LoginRequest(string Email, string Password);

public record RefreshRequest(string RefreshToken);

public record UserResponse(Guid Id, string Email, string FullName, string UiLanguage, string SpokenLanguage);

public record AuthResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAt,
    string RefreshToken,
    DateTime RefreshTokenExpiresAt,
    UserResponse User);

public record ForgotPasswordRequest(string Email);

public record ResetPasswordRequest(string Email, string Otp, string NewPassword);
