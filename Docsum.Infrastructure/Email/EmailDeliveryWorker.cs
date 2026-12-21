using Docsum.Application.Abstractions;
using MailKit.Security;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Docsum.Infrastructure.Email;

public class EmailDeliveryWorker(
    EmailQueue queue,
    IEmailSender sender,
    ILogger<EmailDeliveryWorker> logger,
    IReadOnlyList<TimeSpan>? retryDelays = null) : BackgroundService
{
    private static readonly TimeSpan[] DefaultRetryDelays = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30)];

    private readonly IReadOnlyList<TimeSpan> _retryDelays = retryDelays ?? DefaultRetryDelays;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var email in queue.ReadAllAsync(stoppingToken))
                await DeliverAsync(email, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task DeliverAsync(QueuedEmail email, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await sender.SendAsync(email.To, email.Subject, email.Body, ct);
                logger.LogInformation("Email \"{Subject}\" sent", email.Subject);
                return;
            }
            catch (AuthenticationException ex)
            {
                logger.LogError(ex,
                    "The mail server rejected the login; check Smtp:UserName and Smtp:Password. Email \"{Subject}\" not sent",
                    email.Subject);
                return;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                if (attempt >= _retryDelays.Count)
                {
                    logger.LogError(ex, "Email \"{Subject}\" not sent after {Attempts} attempts",
                        email.Subject, attempt + 1);
                    return;
                }

                logger.LogWarning(ex, "Sending email \"{Subject}\" failed; retrying", email.Subject);
                await Task.Delay(_retryDelays[attempt], ct);
            }
        }
    }
}
