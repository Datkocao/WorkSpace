using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WorkSpace.Data;
using WorkSpace.DTO;
using WorkSpace.Models;

namespace WorkSpace.Services;

/// <summary>Quên mật khẩu bằng mã OTP gửi qua email.</summary>
public class PasswordResetService(AppDbContext db, EmailQueue emails, IOptions<JwtOptions> jwt, IAuditService audit)
{
    private const int OtpMinutes = 10;
    private const int MaxAttempts = 5;
    private const int ResendSeconds = 60;
    private const int MaxCodesPerHour = 5;

    private const string BadOtp = "Mã OTP không đúng hoặc đã hết hạn.";

    /// <summary>Luôn kết thúc như nhau, dù email có tồn tại hay không.</summary>
    public async Task RequestAsync(ForgotPasswordRequest request, CancellationToken ct)
    {
        var email = Normalize(request.Email);
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Email == email && x.IsActive, ct);
        if (user is null)
        {
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var now = DateTime.UtcNow;

        // Khóa dòng người dùng để hai yêu cầu đồng thời không cùng tạo mã.
        await db.Users
            .Where(x => x.Id == user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedAt, now), ct);

        var codes = db.UserTokens.Where(x => x.UserId == user.Id && x.Purpose == UserTokenPurpose.PasswordResetOtp);

        var tooSoon = await codes.AnyAsync(x => x.CreatedAt > now.AddSeconds(-ResendSeconds), ct);
        var tooMany = await codes.CountAsync(x => x.CreatedAt > now.AddHours(-1), ct) >= MaxCodesPerHour;
        if (tooSoon || tooMany)
        {
            return;
        }

        // Mã mới làm mọi mã cũ hết hiệu lực.
        await codes
            .Where(x => x.ConsumedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ConsumedAt, now).SetProperty(x => x.UpdatedAt, now), ct);

        var otp = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        db.UserTokens.Add(new UserToken
        {
            UserId = user.Id,
            Purpose = UserTokenPurpose.PasswordResetOtp,
            CodeHash = HashOtp(user.Id, otp),
            ExpiresAt = now.AddMinutes(OtpMinutes),
        });

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        emails.Enqueue(new EmailMessage(
            user.Email,
            "Mã đặt lại mật khẩu WorkSpace",
            $"Mã OTP của bạn là: {otp}\nMã có hiệu lực trong {OtpMinutes} phút.\nNếu bạn không yêu cầu, hãy bỏ qua email này."));
    }

    public async Task<ServiceResult<bool>> ResetAsync(ResetPasswordRequest request, CancellationToken ct)
    {
        var password = request.NewPassword ?? string.Empty;
        if (password.Length < 8 || Encoding.UTF8.GetByteCount(password) > 72)
        {
            return Fail("Mật khẩu phải có ít nhất 8 ký tự và không quá 72 byte.");
        }

        var email = Normalize(request.Email);
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Email == email && x.IsActive, ct);
        if (user is null)
        {
            return Fail(BadOtp);
        }

        var now = DateTime.UtcNow;
        var code = await db.UserTokens.AsNoTracking()
            .Where(x => x.UserId == user.Id && x.Purpose == UserTokenPurpose.PasswordResetOtp && x.ConsumedAt == null)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(ct);
        if (code is null)
        {
            return Fail(BadOtp);
        }

        // Tính một lượt thử TRƯỚC khi so mã, bằng một câu UPDATE có điều kiện.
        var allowed = await db.UserTokens
            .Where(x => x.Id == code.Id && x.ConsumedAt == null && x.ExpiresAt > now && x.AttemptCount < MaxAttempts)
            .ExecuteUpdateAsync(
                s => s.SetProperty(x => x.AttemptCount, x => x.AttemptCount + 1).SetProperty(x => x.UpdatedAt, now),
                ct);

        var matches = CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(HashOtp(user.Id, (request.Otp ?? string.Empty).Trim())),
            Encoding.UTF8.GetBytes(code.CodeHash));

        if (allowed == 0 || !matches)
        {
            return Fail(BadOtp);
        }

        var passwordHash = BCrypt.Net.BCrypt.HashPassword(password, 12);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var claimed = await db.UserTokens
            .Where(x => x.Id == code.Id && x.ConsumedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ConsumedAt, now).SetProperty(x => x.UpdatedAt, now), ct);
        if (claimed == 0)
        {
            return Fail(BadOtp);
        }

        await db.Users
            .Where(x => x.Id == user.Id)
            .ExecuteUpdateAsync(
                s => s.SetProperty(x => x.PasswordHash, passwordHash).SetProperty(x => x.UpdatedAt, now),
                ct);

        // Đổi mật khẩu thì đăng xuất mọi phiên.
        await db.RefreshTokens
            .Where(x => x.UserId == user.Id && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now).SetProperty(x => x.UpdatedAt, now), ct);

        audit.Add(null, user.Id, "auth.password_reset", "user", user.Id);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return ServiceResult<bool>.Ok(true);
    }

    // HMAC bằng khóa server: lộ database cũng không dò ngược được mã 6 số.
    private string HashOtp(Guid userId, string otp) => Convert.ToBase64String(
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(jwt.Value.Key), Encoding.UTF8.GetBytes($"otp:{userId}:{otp}")));

    private static string Normalize(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    private static ServiceResult<bool> Fail(string message) =>
        ServiceResult<bool>.Fail(ServiceError.Validation, message);
}
