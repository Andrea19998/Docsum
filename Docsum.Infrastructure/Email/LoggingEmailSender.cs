using Docsum.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace Docsum.Infrastructure.Email;

/// <summary>
/// Development stand-in for a mail server: writes each email to the API log, where you can copy the
/// confirmation link. Replace with an SMTP or mail-API sender before real users sign up.
/// </summary>
public class LoggingEmailSender(ILogger<LoggingEmailSender> logger) : IEmailSender
{
    public Task SendAsync(string to, string subject, string body, CancellationToken ct)
    {
        logger.LogWarning("EMAIL (not sent, dev mode) to {To}: {Subject}\n{Body}", to, subject, body);
        return Task.CompletedTask;
    }
}
