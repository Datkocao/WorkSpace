using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Google.Apis.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;
using WorkSpace.Data;
using WorkSpace.DTO;
using WorkSpace.Models;

namespace WorkSpace.Services;

public class AuthService(AppDbContext db, TokenService tokens, IConfiguration config, IAuditService audit,
    IMemoryCache cache, EmailQueue emails)
{
    private const int OtpMinutes = 10;
    private const int MaxOtpAttempts = 5;
    private const int ResendSeconds = 60;
    private const string BadOtp = "Mã OTP không đúng hoặc đã hết hạn.";

    // Chỉ giữ mã, không giữ mật khẩu: người xác minh được email mới là người đặt mật khẩu.
    private sealed class PendingOtp
    {
        public required string Hash { get; init; }
        public required DateTime SentAt { get; init; }
        public int Attempts;
    }

    private const int WorkFactor = 12;

    private const string WrongLogin = "Email hoặc mật khẩu không đúng.";

    private const string BadRefreshToken = "Phiên đăng nhập không hợp lệ hoặc đã hết hạn.";

    // Dùng khi email không tồn tại, để thời gian phản hồi không lộ email nào đã đăng ký.
    private static readonly Lazy<string> DummyHash =
        new(() => BCrypt.Net.BCrypt.HashPassword("mat-khau-gia", WorkFactor));

    /// <summary>Bước 1: kiểm tra thông tin rồi gửi mã OTP. Chưa tạo tài khoản.</summary>
    public async Task<ServiceResult<bool>> RequestRegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var email = Normalize(request.Email);
        var error = ValidateRegistration(email, (request.FullName ?? string.Empty).Trim(), request.Password ?? string.Empty);
        if (error is not null) return ServiceResult<bool>.Fail(ServiceError.Validation, error);

        if (await db.Users.AnyAsync(x => x.Email == email, ct))
        {
            return ServiceResult<bool>.Fail(ServiceError.Conflict, "Tài khoản đã tồn tại.");
        }

        var key = $"register:{email}";
        if (cache.TryGetValue(key, out PendingOtp? old) && old!.SentAt > DateTime.UtcNow.AddSeconds(-ResendSeconds))
        {
            return ServiceResult<bool>.Fail(ServiceError.Conflict, "Mã vừa được gửi. Hãy đợi 1 phút rồi thử lại.");
        }

        var otp = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        cache.Set(key, new PendingOtp { Hash = TokenService.Hash(otp), SentAt = DateTime.UtcNow },
            TimeSpan.FromMinutes(OtpMinutes));
        emails.Enqueue(new EmailMessage(
            email,
            "Mã xác minh đăng ký WorkSpace",
            $"Mã OTP của bạn là: {otp}\nMã có hiệu lực trong {OtpMinutes} phút.\nNếu bạn không đăng ký, hãy bỏ qua email này."));

        return ServiceResult<bool>.Ok(true);
    }

    /// <summary>Bước 2: đúng mã thì tạo tài khoản và đăng nhập luôn.</summary>
    public async Task<ServiceResult<AuthResponse>> VerifyRegisterAsync(VerifyRegisterRequest request, CancellationToken ct)
    {
        var email = Normalize(request.Email);
        var fullName = (request.FullName ?? string.Empty).Trim();
        var password = request.Password ?? string.Empty;

        var error = ValidateRegistration(email, fullName, password);
        if (error is not null) return Fail(ServiceError.Validation, error);

        if (await db.Users.AnyAsync(x => x.Email == email, ct))
        {
            return Fail(ServiceError.Conflict, "Tài khoản đã tồn tại.");
        }

        var key = $"register:{email}";
        if (!cache.TryGetValue(key, out PendingOtp? pending)
            || Interlocked.Increment(ref pending!.Attempts) > MaxOtpAttempts
            || pending.Hash != TokenService.Hash((request.Otp ?? string.Empty).Trim()))
        {
            return Fail(ServiceError.Validation, BadOtp);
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
            return Fail(ServiceError.Conflict, "Tài khoản đã tồn tại.");
        }

        cache.Remove(key);
        return ServiceResult<AuthResponse>.Ok(response);
    }

    private static string? ValidateRegistration(string email, string fullName, string password)
    {
        if (email.Length > 320 || !new EmailAddressAttribute().IsValid(email)) return "Email không hợp lệ.";
        if (fullName.Length is 0 or > 200) return "Họ tên phải từ 1 đến 200 ký tự.";

        // BCrypt chỉ xử lý tối đa 72 byte.
        return password.Length < 8 || Encoding.UTF8.GetByteCount(password) > 72
            ? "Mật khẩu phải có ít nhất 8 ký tự và không quá 72 byte."
            : null;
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

    public string? GoogleClientId => config["Google:ClientId"];

    public async Task<ServiceResult<AuthResponse>> GoogleLoginAsync(GoogleLoginRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(GoogleClientId))
        {
            return Fail(ServiceError.Validation, "Máy chủ chưa cấu hình đăng nhập Google.");
        }

        GoogleJsonWebSignature.Payload google;
        try
        {
            google = await GoogleJsonWebSignature.ValidateAsync(
                request.Credential ?? string.Empty,
                new GoogleJsonWebSignature.ValidationSettings { Audience = [GoogleClientId] });
        }
        catch (InvalidJwtException)
        {
            return Fail(ServiceError.Unauthorized, "Không xác thực được tài khoản Google.");
        }

        var email = Normalize(google.Email);
        if (!google.EmailVerified || email.Length is 0 or > 320)
        {
            return Fail(ServiceError.Unauthorized, "Email Google chưa được xác minh.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var link = await db.UserExternalLogins.FirstOrDefaultAsync(
            x => x.Provider == ExternalLoginProvider.Google && x.ProviderSubject == google.Subject, ct);
        var user = link is null
            ? await db.Users.FirstOrDefaultAsync(x => x.Email == email, ct)
            : await db.Users.FirstOrDefaultAsync(x => x.Id == link.UserId, ct);

        if (user is { IsActive: false })
        {
            return Fail(ServiceError.Forbidden, "Tài khoản đã bị khóa.");
        }

        if (user is null)
        {
            var name = string.IsNullOrWhiteSpace(google.Name) ? email : google.Name.Trim();
            user = new User { Email = email, FullName = name.Length > 200 ? name[..200] : name };
            db.Users.Add(user);
        }
        else if (link is null)
        {
            // Chỉ tin email để liên kết khi Google quản lý hộp thư đó (Gmail hoặc Google Workspace).
            if (!email.EndsWith("@gmail.com") && string.IsNullOrEmpty(google.HostedDomain))
            {
                return Fail(ServiceError.Conflict, "Email này đã đăng ký. Hãy đăng nhập bằng mật khẩu.");
            }

            // Đăng ký thường không xác minh email: bỏ mật khẩu và phiên cũ để người đăng ký trước không vào được.
            var now = DateTime.UtcNow;
            user.PasswordHash = null;
            await db.RefreshTokens
                .Where(x => x.UserId == user.Id && x.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now).SetProperty(x => x.UpdatedAt, now), ct);
            audit.Add(null, user.Id, "auth.google_linked", "user", user.Id);
        }

        if (link is null)
        {
            db.UserExternalLogins.Add(new UserExternalLogin
            {
                UserId = user.Id,
                Provider = ExternalLoginProvider.Google,
                ProviderSubject = google.Subject,
            });
        }

        if (google.Picture is { Length: <= 1000 })
        {
            user.AvatarUrl = google.Picture;
        }

        user.LastLoginAt = DateTime.UtcNow;
        var response = AddSession(user);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Fail(ServiceError.Conflict, "Vui lòng thử đăng nhập lại.");
        }

        await transaction.CommitAsync(ct);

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
        new(user.Id, user.Email, user.FullName, user.UiLanguage, user.SpokenLanguage,
            user.AvatarUrl, user.PasswordHash is not null);

    private static string Normalize(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    private static ServiceResult<AuthResponse> Fail(ServiceError error, string message) =>
        ServiceResult<AuthResponse>.Fail(error, message);
}
