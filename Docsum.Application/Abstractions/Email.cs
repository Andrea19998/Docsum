namespace Docsum.Application.Abstractions;

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body, CancellationToken ct);
}

/// <summary>Signs and checks the payload of email confirmation links (tamper-proof, expiring).</summary>
public interface IEmailVerificationTokens
{
    string Create(string payload);

    /// <summary>The original payload, or null when the token is forged, damaged or expired.</summary>
    string? Read(string token);
}
