using Docsum.Application.Abstractions;

namespace Docsum.Application.UnitTests.Fakes;

public record SentEmail(string To, string Subject, string Body);

public class FakeEmailSender : IEmailSender
{
    public List<SentEmail> Sent { get; } = [];

    public Task SendAsync(string to, string subject, string body, CancellationToken ct)
    {
        Sent.Add(new SentEmail(to, subject, body));
        return Task.CompletedTask;
    }
}
