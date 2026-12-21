using Microsoft.AspNetCore.DataProtection;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Docsum.Application.Abstractions;
using Docsum.Infrastructure.Email;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Docsum.Infrastructure.UnitTests.Email;

public class SmtpEmailSenderTests
{
    private const string Link = "http://localhost:5173/verify-email?token=CfDJ8abc%2Bdef%3D";

    [Fact]
    public async Task SendsTheMessage_WithLoginAndIntactLink()
    {
        using var server = new FakeSmtpServer();
        var sender = Sender(server.Port, SmtpSecurity.None);

        await sender.SendAsync("anna@example.com", "Confirm your Docsum account", $"Grüße\n{Link}\n", default);

        var message = await server.Message.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("docsum@example.com", message.From.Mailboxes.Single().Address);
        Assert.Equal("Docsum", message.From.Mailboxes.Single().Name);
        Assert.Equal("anna@example.com", message.To.Mailboxes.Single().Address);
        Assert.Equal("Confirm your Docsum account", message.Subject);
        Assert.Contains("Grüße", message.TextBody);
        Assert.Contains(Link, message.TextBody);
        Assert.Equal("\0docsum@example.com\0secret", server.Login);
    }

    [Fact]
    public async Task StartTls_RefusesAServerWithoutEncryption_BeforeSendingThePassword()
    {
        using var server = new FakeSmtpServer();
        var sender = Sender(server.Port, SmtpSecurity.StartTls);

        await Assert.ThrowsAsync<NotSupportedException>(
            () => sender.SendAsync("anna@example.com", "Hi", "Body", default));

        Assert.Null(server.Login);
    }

    private static SmtpEmailSender Sender(int port, SmtpSecurity security) => new(Options.Create(new SmtpOptions
    {
        Host = "127.0.0.1", Port = port, Security = security,
        UserName = "docsum@example.com", Password = "secret"
    }));

    private sealed class FakeSmtpServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly TaskCompletionSource<MimeMessage> _message = new();

        public FakeSmtpServer()
        {
            _listener.Start();
            _ = ServeAsync();
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
        public string? Login { get; private set; }
        public Task<MimeMessage> Message => _message.Task;

        private async Task ServeAsync()
        {
            try
            {
                using var connection = await _listener.AcceptTcpClientAsync();
                using var reader = new StreamReader(connection.GetStream(), Encoding.Latin1);
                await using var writer = new StreamWriter(connection.GetStream(), Encoding.Latin1)
                    { NewLine = "\r\n", AutoFlush = true };

                await writer.WriteLineAsync("220 fake");
                while (await reader.ReadLineAsync() is { } line)
                {
                    if (line.StartsWith("EHLO"))
                        await writer.WriteAsync("250-fake\r\n250 AUTH PLAIN\r\n");
                    else if (line.StartsWith("AUTH PLAIN "))
                    {
                        Login = Encoding.UTF8.GetString(Convert.FromBase64String(line["AUTH PLAIN ".Length..]));
                        await writer.WriteLineAsync("235 ok");
                    }
                    else if (line == "DATA")
                    {
                        await writer.WriteLineAsync("354 go");
                        var data = new StringBuilder();
                        while (await reader.ReadLineAsync() is { } part && part != ".")
                            data.Append(part.StartsWith('.') ? part[1..] : part).Append("\r\n");
                        _message.SetResult(await MimeMessage.LoadAsync(
                            new MemoryStream(Encoding.Latin1.GetBytes(data.ToString()))));
                        await writer.WriteLineAsync("250 ok");
                    }
                    else if (line == "QUIT")
                    {
                        await writer.WriteLineAsync("221 bye");
                        return;
                    }
                    else
                        await writer.WriteLineAsync("250 ok");
                }
            }
            catch (Exception ex)
            {
                _message.TrySetException(ex);
            }
        }

        public void Dispose() => _listener.Stop();
    }
}

public class EmailDeliveryWorkerTests
{
    [Fact]
    public async Task TemporaryFailure_IsRetried()
    {
        var sender = new ScriptedSender(new IOException("down"), null);

        await DeliverAsync(sender, "first");

        Assert.Equal(["first", "first", "last"], sender.Subjects);
    }

    [Fact]
    public async Task PermanentOutage_GivesUp_AndContinuesWithTheNextEmail()
    {
        var sender = new ScriptedSender(new IOException(), new IOException(), new IOException(), null);

        await DeliverAsync(sender, "first");

        Assert.Equal(["first", "first", "first", "last"], sender.Subjects);
    }

    [Fact]
    public async Task RejectedLogin_IsNotRetried()
    {
        var sender = new ScriptedSender(new AuthenticationException("bad password"), null);

        await DeliverAsync(sender, "first");

        Assert.Equal(["first", "last"], sender.Subjects);
    }

    private static async Task DeliverAsync(ScriptedSender sender, string subject)
    {
        var queue = new EmailQueue(NullLogger<EmailQueue>.Instance);
        using var worker = new EmailDeliveryWorker(queue, sender, NullLogger<EmailDeliveryWorker>.Instance,
            [TimeSpan.Zero, TimeSpan.Zero]);
        await worker.StartAsync(default);
        await queue.SendAsync("anna@example.com", subject, "Body", default);
        await queue.SendAsync("anna@example.com", "last", "Body", default);
        await sender.LastDelivered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await worker.StopAsync(default);
    }

    private sealed class ScriptedSender(params Exception?[] outcomes) : IEmailSender
    {
        private readonly Queue<Exception?> _outcomes = new(outcomes);
        public List<string> Subjects { get; } = [];
        public TaskCompletionSource LastDelivered { get; } = new();

        public Task SendAsync(string to, string subject, string body, CancellationToken ct)
        {
            Subjects.Add(subject);
            if (subject == "last") LastDelivered.TrySetResult();
            else if (_outcomes.TryDequeue(out var error) && error is not null) throw error;
            return Task.CompletedTask;
        }
    }
}

public class EmailRegistrationTests
{
    [Theory]
    [InlineData("", "", typeof(LoggingEmailSender), false)]
    [InlineData("docsum@example.com", "", typeof(LoggingEmailSender), false)]
    [InlineData("docsum@example.com", "secret", typeof(EmailQueue), true)]
    public void SmtpIsUsed_OnlyWithALogin(string userName, string password, Type expected, bool hasWorker)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Smtp:Host"] = "smtp.gmail.com", ["Smtp:Security"] = "StartTls",
            ["Smtp:UserName"] = userName, ["Smtp:Password"] = password
        }).Build();
        var storage = Path.Combine(Path.GetTempPath(), $"docsum-ut-{Guid.NewGuid():N}");
        try
        {
            using var provider = new ServiceCollection().AddLogging().AddDataProtection().Services
                .AddInfrastructure("Host=unused", storage, configuration)
                .AddScoped<Docsum.Application.Documents.DocumentProcessor>()
                .BuildServiceProvider();

            Assert.IsType(expected, provider.GetRequiredService<IEmailSender>());
            Assert.Equal(hasWorker, provider.GetServices<IHostedService>().OfType<EmailDeliveryWorker>().Any());
        }
        finally
        {
            if (Directory.Exists(storage)) Directory.Delete(storage, true);
        }
    }
}
