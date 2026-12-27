using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace WorkSpace.Extensions;

public static class WebSecurityExtensions
{
    public const string AuthRateLimit = "auth";

    private const int AuthRequestsPerMinute = 10;

    public static IServiceCollection AddWorkSpaceWebSecurity(
        this IServiceCollection services, IConfiguration configuration)
    {
        // Để trống danh sách thì không cho origin nào khác gọi API.
        var origins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

        services.AddCors(options => options.AddDefaultPolicy(policy => policy
            .WithOrigins(origins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()));

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, ct) =>
                await context.HttpContext.Response.WriteAsJsonAsync(
                    new { message = "Bạn thử quá nhiều lần. Hãy đợi một phút." }, ct);

            // Đếm riêng theo từng API và địa chỉ IP.
            options.AddPolicy(AuthRateLimit, context => RateLimitPartition.GetFixedWindowLimiter(
                $"{context.Request.Path.Value?.ToLowerInvariant().TrimEnd('/')}|{context.Connection.RemoteIpAddress}",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = AuthRequestsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                }));
        });

        return services;
    }
}
