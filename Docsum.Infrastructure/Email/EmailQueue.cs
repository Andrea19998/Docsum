using System.Threading.Channels;
using Docsum.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace Docsum.Infrastructure.Email;

public record QueuedEmail(string To, string Subject, string Body);

public class EmailQueue(ILogger<EmailQueue> logger) : IEmailSender
{
    private const int Capacity = 500;

    private readonly Channel<QueuedEmail> _channel =
        Channel.CreateBounded<QueuedEmail>(new BoundedChannelOptions(Capacity) { SingleReader = true });

    public IAsyncEnumerable<QueuedEmail> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);

    public Task SendAsync(string to, string subject, string body, CancellationToken ct)
    {
        if (!_channel.Writer.TryWrite(new QueuedEmail(to, subject, body)))
            logger.LogError("Email queue is full; dropped \"{Subject}\"", subject);
        return Task.CompletedTask;
    }
}
