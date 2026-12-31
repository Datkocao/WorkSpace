using System.Text;
using Microsoft.EntityFrameworkCore;
using WorkSpace.Data;
using WorkSpace.DTO;

namespace WorkSpace.Services;

/// <summary>Hồ sơ cá nhân và đổi mật khẩu.</summary>
public class ProfileService(AppDbContext db, IAuditService audit)
{
    private const string UserNotFound = "Không tìm thấy người dùng.";

    public async Task<ServiceResult<UserResponse>> UpdateAsync(
        Guid userId, UpdateProfileRequest request, CancellationToken ct)
    {
        var fullName = (request.FullName ?? string.Empty).Trim();
        if (fullName.Length is 0 or > 200)
        {
            return ServiceResult<UserResponse>.Fail(ServiceError.Validation, "Họ tên phải từ 1 đến 200 ký tự.");
        }

        if (request.UiLanguage is not ("vi" or "en") || request.SpokenLanguage is not ("vi" or "en"))
        {
            return ServiceResult<UserResponse>.Fail(ServiceError.Validation, "Ngôn ngữ phải là vi hoặc en.");
        }

        var user = await db.Users.FirstOrDefaultAsync(x => x.Id == userId && x.IsActive, ct);
        if (user is null)
        {
            return ServiceResult<UserResponse>.Fail(ServiceError.NotFound, UserNotFound);
        }

        user.FullName = fullName;
        user.UiLanguage = request.UiLanguage;
        user.SpokenLanguage = request.SpokenLanguage;
        await db.SaveChangesAsync(ct);

        return ServiceResult<UserResponse>.Ok(
            new UserResponse(user.Id, user.Email, user.FullName, user.UiLanguage, user.SpokenLanguage,
                user.AvatarUrl, user.PasswordHash is not null));
    }

    /// <summary>Đổi mật khẩu xong thì thu hồi mọi refresh token.</summary>
    public async Task<ServiceResult<bool>> ChangePasswordAsync(
        Guid userId, ChangePasswordRequest request, CancellationToken ct)
    {
        var password = request.NewPassword ?? string.Empty;
        if (password.Length < 8 || Encoding.UTF8.GetByteCount(password) > 72)
        {
            return Invalid("Mật khẩu phải có ít nhất 8 ký tự và không quá 72 byte.");
        }

        var user = await db.Users.FirstOrDefaultAsync(x => x.Id == userId && x.IsActive, ct);
        if (user is null)
        {
            return ServiceResult<bool>.Fail(ServiceError.NotFound, UserNotFound);
        }

        if (user.PasswordHash is null
            || !BCrypt.Net.BCrypt.Verify(request.CurrentPassword ?? string.Empty, user.PasswordHash))
        {
            return Invalid("Mật khẩu hiện tại không đúng.");
        }

        var now = DateTime.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(password, 12);
        audit.Add(null, userId, "auth.password_changed", "user", userId);
        await db.SaveChangesAsync(ct);
        await db.RefreshTokens
            .Where(x => x.UserId == userId && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now).SetProperty(x => x.UpdatedAt, now), ct);

        await transaction.CommitAsync(ct);

        return ServiceResult<bool>.Ok(true);
    }

    private static ServiceResult<bool> Invalid(string message) =>
        ServiceResult<bool>.Fail(ServiceError.Validation, message);
}
