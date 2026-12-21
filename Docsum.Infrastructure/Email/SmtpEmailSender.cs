using Docsum.Application.Abstractions;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Docsum.Infrastructure.Email;

public class SmtpEmailSender(IOptions<SmtpOptions> options) : IEmailSender
{
    private readonly SmtpOptions _options = options.Value;

    public async Task SendAsync(string to, string subject, string body, CancellationToken ct)
    {
        var from = string.IsNullOrWhiteSpace(_options.FromAddress) ? _options.UserName : _options.FromAddress;

        using var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_options.FromName, from));
        message.To.Add(new MailboxAddress(string.Empty, to));
        message.Subject = subject;
        message.Body = new TextPart("plain") { Text = body };

        using var client = new SmtpClient();
        client.Timeout = _options.TimeoutSeconds * 1000;
        await client.ConnectAsync(_options.Host, _options.Port, _options.Security switch
        {
            SmtpSecurity.SslOnConnect => SecureSocketOptions.SslOnConnect,
            SmtpSecurity.None => SecureSocketOptions.None,
            _ => SecureSocketOptions.StartTls
        }, ct);
        await client.AuthenticateAsync(_options.UserName, _options.Password, ct);
        await client.SendAsync(new SmtpSendRequest(message), ct);
        await client.DisconnectAsync(true, ct);
    }
}
