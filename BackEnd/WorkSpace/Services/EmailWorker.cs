namespace WorkSpace.Services;

/// <summary>Gửi lần lượt các email trong hàng đợi. Lỗi gửi chỉ ghi log, không làm dừng ứng dụng.</summary>
public class EmailWorker(EmailQueue queue, IEmailSender sender, ILogger<EmailWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var email in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                await sender.SendAsync(email, stoppingToken);
                logger.LogInformation("Đã gửi email.");
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                // Không ghi nội dung email vào log vì có mã OTP.
                logger.LogError(ex, "Gửi email thất bại.");
            }
        }
    }
}
