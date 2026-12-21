namespace WorkSpace.Models;

/// <summary>Tài khoản người dùng. Dùng chung giữa các tổ chức (không có OrganizationId).</summary>
public class User : Entity
{
    /// <summary>Email, luôn lưu chữ thường (ứng dụng chuẩn hóa trước khi ghi; database có ràng buộc kiểm tra).</summary>
    public string Email { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    /// <summary>Rỗng nếu tài khoản chỉ đăng nhập bằng Google.</summary>
    public string? PasswordHash { get; set; }

    public string? AvatarUrl { get; set; }

    /// <summary>Ngôn ngữ giao diện: vi hoặc en.</summary>
    public string UiLanguage { get; set; } = "vi";

    /// <summary>Ngôn ngữ nói mặc định khi họp (dùng cho dịch giọng nói).</summary>
    public string SpokenLanguage { get; set; } = "vi";

    public bool IsActive { get; set; } = true;

    public bool IsSystemAdmin { get; set; }

    public DateTime? LastLoginAt { get; set; }
}
