using System.Threading.Channels;

namespace WorkSpace.Services;

/// <summary>Hàng đợi email trong bộ nhớ, để API không phải chờ máy chủ SMTP.</summary>
public class EmailQueue
{
    private readonly Channel<EmailMessage> _channel = Channel.CreateBounded<EmailMessage>(
        new BoundedChannelOptions(100) { FullMode = BoundedChannelFullMode.DropWrite });

    public void Enqueue(EmailMessage email) => _channel.Writer.TryWrite(email);

    public IAsyncEnumerable<EmailMessage> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}
