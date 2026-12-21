using Docsum.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace Docsum.Infrastructure.Email;

public class LoggingEmailSender(ILogger<LoggingEmailSender> logger) : IEmailSender
{
    public Task SendAsync(string to, string subject, string body, CancellationToken ct)
    {
        logger.LogWarning("EMAIL (not sent, dev mode) to {To}: {Subject}\n{Body}", to, subject, body);
        return Task.CompletedTask;
    }
}
