namespace WorkSpace.Models;

/// <summary>Nhà cung cấp đăng nhập bên ngoài. Lưu dạng chữ trong database.</summary>
public enum ExternalLoginProvider
{
    Google,
}

/// <summary>Mục đích của một mã dùng một lần gửi cho người dùng. Lưu dạng chữ trong database.</summary>
public enum UserTokenPurpose
{
    PasswordResetOtp,
}

/// <summary>Liên kết một tài khoản với danh tính ở nhà cung cấp bên ngoài (Google OAuth).</summary>
public class UserExternalLogin : Entity
{
    public Guid UserId { get; set; }

    public ExternalLoginProvider Provider { get; set; }

    /// <summary>Mã định danh người dùng do nhà cung cấp cấp (claim sub).</summary>
    public string ProviderSubject { get; set; } = string.Empty;
}

/// <summary>Refresh token (chỉ lưu bản băm). Xoay vòng theo FamilyId để phát hiện dùng lại token cũ.</summary>
public class RefreshToken : Entity
{
    public Guid UserId { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    /// <summary>Các token cùng một chuỗi xoay vòng chia sẻ FamilyId; thu hồi cả họ khi phát hiện dùng lại.</summary>
    public Guid FamilyId { get; set; }

    public DateTime ExpiresAt { get; set; }

    public DateTime? RevokedAt { get; set; }

    public Guid? ReplacedByTokenId { get; set; }
}

/// <summary>Mã dùng một lần (ví dụ OTP đặt lại mật khẩu). Chỉ lưu bản băm của mã.</summary>
public class UserToken : Entity
{
    public Guid UserId { get; set; }

    public UserTokenPurpose Purpose { get; set; }

    public string CodeHash { get; set; } = string.Empty;

    /// <summary>Số lần nhập sai, dùng để khóa mã sau quá nhiều lần thử.</summary>
    public int AttemptCount { get; set; }

    public DateTime ExpiresAt { get; set; }

    public DateTime? ConsumedAt { get; set; }
}
