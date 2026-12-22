namespace Docsum.Application.Abstractions;

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body, CancellationToken ct);
}
public interface IEmailVerificationTokens
{
    string Create(string payload);

    string? Read(string token);
}
