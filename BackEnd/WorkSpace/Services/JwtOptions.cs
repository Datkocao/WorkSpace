namespace WorkSpace.Services;

/// <summary>Cấu hình JWT. Key lấy từ user-secrets hoặc biến môi trường, không ghi vào appsettings.json.</summary>
public class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Key { get; set; } = string.Empty;

    public string Issuer { get; set; } = "WorkSpace";

    public string Audience { get; set; } = "WorkSpace";

    public int AccessTokenMinutes { get; set; } = 15;

    public int RefreshTokenDays { get; set; } = 7;
}
