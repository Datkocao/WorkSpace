using System.ComponentModel.DataAnnotations;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using WorkSpace.Data;
using WorkSpace.DTO;
using WorkSpace.Models;

namespace WorkSpace.Services;

public class AuthService(AppDbContext db, TokenService tokens)
{
    private const int WorkFactor = 12;

    private const string WrongLogin = "Email hoặc mật khẩu không đúng.";

    private const string BadRefreshToken = "Phiên đăng nhập không hợp lệ hoặc đã hết hạn.";

    // Dùng khi email không tồn tại, để thời gian phản hồi không lộ email nào đã đăng ký.
    private static readonly Lazy<string> DummyHash =
        new(() => BCrypt.Net.BCrypt.HashPassword("mat-khau-gia", WorkFactor));

    public async Task<ServiceResult<AuthResponse>> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var email = Normalize(request.Email);
        var fullName = (request.FullName ?? string.Empty).Trim();
        var password = request.Password ?? string.Empty;

        if (email.Length > 320 || !new EmailAddressAttribute().IsValid(email))
        {
            return Fail(ServiceError.Validation, "Email không hợp lệ.");
        }

        if (fullName.Length is 0 or > 200)
        {
            return Fail(ServiceError.Validation, "Họ tên phải từ 1 đến 200 ký tự.");
        }

        // BCrypt chỉ xử lý tối đa 72 byte.
        if (password.Length < 8 || Encoding.UTF8.GetByteCount(password) > 72)
        {
            return Fail(ServiceError.Validation, "Mật khẩu phải có ít nhất 8 ký tự và không quá 72 byte.");
        }

        if (await db.Users.AnyAsync(x => x.Email == email, ct))
        {
            return Fail(ServiceError.Conflict, "Email đã được đăng ký.");
        }

        var user = new User
        {
            Email = email,
            FullName = fullName,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password, WorkFactor),
            LastLoginAt = DateTime.UtcNow,
        };
        db.Users.Add(user);

        var response = AddSession(user);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Hai yêu cầu đăng ký cùng email chạy đồng thời.
            return Fail(ServiceError.Conflict, "Email đã được đăng ký.");
        }

        return ServiceResult<AuthResponse>.Ok(response);
    }

    public async Task<ServiceResult<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var email = Normalize(request.Email);
        var password = request.Password ?? string.Empty;

        var user = await db.Users.FirstOrDefaultAsync(x => x.Email == email, ct);

        var passwordOk = BCrypt.Net.BCrypt.Verify(password, user?.PasswordHash ?? DummyHash.Value);

        if (user?.PasswordHash is null || !passwordOk)
        {
            return Fail(ServiceError.Unauthorized, WrongLogin);
        }

        if (!user.IsActive)
        {
            return Fail(ServiceError.Forbidden, "Tài khoản đã bị khóa.");
        }

        user.LastLoginAt = DateTime.UtcNow;
        var response = AddSession(user);
        await db.SaveChangesAsync(ct);

        return ServiceResult<AuthResponse>.Ok(response);
    }

    public async Task<ServiceResult<AuthResponse>> RefreshAsync(RefreshRequest request, CancellationToken ct)
    {
        var current = await FindRefreshTokenAsync(request.RefreshToken, ct);
        if (current is null)
        {
            return Fail(ServiceError.Unauthorized, BadRefreshToken);
        }

        var now = DateTime.UtcNow;

        if (current.RevokedAt is not null)
        {
            // Token đã được đổi mà còn bị dùng lại: coi như bị lộ, thu hồi cả chuỗi.
            if (current.ReplacedByTokenId is not null)
            {
                await RevokeFamilyAsync(current.FamilyId, ct);
            }

            return Fail(ServiceError.Unauthorized, BadRefreshToken);
        }

        var user = await db.Users.FirstOrDefaultAsync(x => x.Id == current.UserId, ct);
        if (current.ExpiresAt <= now || user is null || !user.IsActive)
        {
            return Fail(ServiceError.Unauthorized, BadRefreshToken);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var (rawToken, next) = tokens.CreateRefreshToken(user.Id, current.FamilyId);
        db.RefreshTokens.Add(next); // Id được sinh ngay khi Add

        // Giành quyền nguyên tử: chỉ một yêu cầu thu hồi được token cũ.
        var claimed = await db.RefreshTokens
            .Where(x => x.Id == current.Id && x.RevokedAt == null)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(x => x.RevokedAt, now)
                    .SetProperty(x => x.ReplacedByTokenId, next.Id)
                    .SetProperty(x => x.UpdatedAt, now),
                ct);

        if (claimed == 0)
        {
            await transaction.RollbackAsync(ct);
            await RevokeFamilyAsync(current.FamilyId, ct);
            return Fail(ServiceError.Unauthorized, BadRefreshToken);
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return ServiceResult<AuthResponse>.Ok(BuildResponse(user, rawToken, next));
    }

    /// <summary>Thu hồi cả chuỗi của refresh token. Token lạ cũng trả thành công (không lộ thông tin).</summary>
    public async Task LogoutAsync(RefreshRequest request, CancellationToken ct)
    {
        var current = await FindRefreshTokenAsync(request.RefreshToken, ct);
        if (current is not null)
        {
            await RevokeFamilyAsync(current.FamilyId, ct);
        }
    }

    public async Task<ServiceResult<UserResponse>> GetCurrentUserAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == userId && x.IsActive, ct);

        return user is null
            ? ServiceResult<UserResponse>.Fail(ServiceError.NotFound, "Không tìm thấy người dùng.")
            : ServiceResult<UserResponse>.Ok(ToUserResponse(user));
    }

    private async Task<RefreshToken?> FindRefreshTokenAsync(string? token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var hash = TokenService.Hash(token);
        return await db.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(x => x.TokenHash == hash, ct);
    }

    private async Task RevokeFamilyAsync(Guid familyId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;

        await db.RefreshTokens
            .Where(x => x.FamilyId == familyId && x.RevokedAt == null)
            .ExecuteUpdateAsync(
                s => s.SetProperty(x => x.RevokedAt, now).SetProperty(x => x.UpdatedAt, now),
                ct);
    }

    // Thêm một chuỗi refresh token mới; người gọi chịu trách nhiệm SaveChanges.
    private AuthResponse AddSession(User user)
    {
        // User mới đã có Id ngay sau db.Users.Add.
        var (rawToken, entity) = tokens.CreateRefreshToken(user.Id, Guid.NewGuid());
        db.RefreshTokens.Add(entity);

        return BuildResponse(user, rawToken, entity);
    }

    private AuthResponse BuildResponse(User user, string rawRefreshToken, RefreshToken refreshToken)
    {
        var (accessToken, expiresAt) = tokens.CreateAccessToken(user);

        return new AuthResponse(accessToken, expiresAt, rawRefreshToken, refreshToken.ExpiresAt, ToUserResponse(user));
    }

    private static UserResponse ToUserResponse(User user) =>
        new(user.Id, user.Email, user.FullName, user.UiLanguage, user.SpokenLanguage);

    private static string Normalize(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    private static ServiceResult<AuthResponse> Fail(ServiceError error, string message) =>
        ServiceResult<AuthResponse>.Fail(error, message);
}
