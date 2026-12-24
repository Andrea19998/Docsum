namespace Docsum.Application.Abstractions;

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body, CancellationToken ct);
}

public enum EmailTokenPurpose { ConfirmEmail, ResetPassword }

public interface IEmailTokens
{
    string Create(EmailTokenPurpose purpose, string payload);

    string? Read(EmailTokenPurpose purpose, string token);
}
