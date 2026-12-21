using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using WorkSpace.Data;

namespace Microsoft.Extensions.DependencyInjection;

public static class DatabaseServiceCollectionExtensions
{
    /// <summary>
    /// Đăng ký AppDbContext dùng PostgreSQL (Npgsql), đặt tên bảng và cột dạng snake_case.
    /// Chuỗi kết nối lấy từ ConnectionStrings:DefaultConnection (user-secrets hoặc biến môi trường).
    /// </summary>
    public static IServiceCollection AddWorkSpaceDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Thiếu ConnectionStrings:DefaultConnection. Đặt bằng dotnet user-secrets (xem CLAUDE.md mục 5).");
        }

        services.AddDbContext<AppDbContext>(options => options
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention());

        return services;
    }
}
