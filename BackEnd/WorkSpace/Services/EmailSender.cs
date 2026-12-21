using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace WorkSpace.Services;

/// <summary>Cấu hình SMTP. User và Password lấy từ user-secrets hoặc biến môi trường.</summary>
public class SmtpOptions
{
    public const string SectionName = "Smtp";

    public string Host { get; set; } = "smtp.gmail.com";

    public int Port { get; set; } = 587;

    public string User { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string FromName { get; set; } = "WorkSpace";
}

public record EmailMessage(string To, string Subject, string Body);

public interface IEmailSender
{
    Task SendAsync(EmailMessage email, CancellationToken ct);
}

public class SmtpEmailSender(IOptions<SmtpOptions> options) : IEmailSender
{
    private readonly SmtpOptions _smtp = options.Value;

    public async Task SendAsync(EmailMessage email, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_smtp.User) || string.IsNullOrWhiteSpace(_smtp.Password))
        {
            throw new InvalidOperationException("Chưa cấu hình Smtp:User và Smtp:Password trong user-secrets.");
        }

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_smtp.FromName, _smtp.User));
        message.To.Add(MailboxAddress.Parse(email.To));
        message.Subject = email.Subject;
        message.Body = new TextPart("plain") { Text = email.Body };

        using var client = new SmtpClient { Timeout = 20_000 };
        await client.ConnectAsync(_smtp.Host, _smtp.Port, SecureSocketOptions.StartTls, ct);
        // Google hiển thị mật khẩu ứng dụng có dấu cách; bỏ đi trước khi đăng nhập.
        await client.AuthenticateAsync(_smtp.User, _smtp.Password.Replace(" ", ""), ct);
        await client.SendAsync(message, ct);
        await client.DisconnectAsync(true, ct);
    }
}
