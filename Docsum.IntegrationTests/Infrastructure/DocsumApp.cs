using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Docsum.Application.Abstractions;
using Docsum.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Docsum.IntegrationTests.Infrastructure;

public sealed partial class DocsumApp(string connectionString) : WebApplicationFactory<Program>
{
    public string ConnectionString { get; } = connectionString;
    public string StoragePath { get; } = Path.Combine(Path.GetTempPath(), $"docsum-it-{Guid.NewGuid():N}");
    public CapturingEmailSender Emails { get; } = new();
    public ControllableVisionReader Vision { get; } = new();
    public LogCapture Logs { get; } = new();

    public static async Task<DocsumApp> StartAsync(PostgresContainer postgres)
    {
        var app = new DocsumApp(await postgres.CreateDatabaseAsync());
        await using (var db = app.CreateDbContext())
            await db.Database.MigrateAsync();
        return app;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", ConnectionString);
        builder.UseSetting("Storage:Path", StoragePath);

        builder.ConfigureLogging(logging => logging.AddProvider(Logs));
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IEmailSender>(Emails);
            services.AddSingleton<IBreachedPasswordChecker, FixedBreachedPasswordChecker>();
            services.AddSingleton<IDocumentSummarizer, FixedSummarizer>();
            services.AddSingleton<IOcrEngine, NoOcrEngine>();
            services.AddSingleton<IChatCompletion, EchoChatCompletion>();
            services.AddSingleton<IVisionReader>(Vision);
        });
    }

    public AppDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(ConnectionString).Options);

    public HttpClient CreateBrowser() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
        HandleCookies = true
    });

    public const string Password = "correct horse battery staple";

    public async Task<HttpClient> SignedInBrowserAsync(string email)
    {
        var browser = CreateBrowser();
        (await browser.PostAsJsonAsync("/api/auth/register", new { email, password = Password }))
            .EnsureSuccessStatusCode();
        (await browser.PostAsJsonAsync("/api/auth/verify-email", new { token = ConfirmationTokenFor(email) }))
            .EnsureSuccessStatusCode();
        return browser;
    }

    public string ConfirmationTokenFor(string email) => TokenFor(email, "Confirm your Docsum account");

    public string PasswordResetTokenFor(string email) => TokenFor(email, "Reset your Docsum password");

    private string TokenFor(string email, string subject)
    {
        var mail = Emails.Sent.Last(m => m.To == email && m.Subject == subject);
        return Uri.UnescapeDataString(TokenInLink().Match(mail.Body).Groups[1].Value);
    }

    public async Task WaitForLogAsync(string text, TimeSpan? timeout = null)
    {
        await Eventually.TrueAsync(() => Task.FromResult(Logs.Messages.Any(m => m.Contains(text))),
            timeout, $"log message containing \"{text}\"");
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (Directory.Exists(StoragePath)) Directory.Delete(StoragePath, recursive: true);
    }

    [GeneratedRegex(@"(?:verify-email|reset-password)\?token=([^\s""<]+)")]
    private static partial Regex TokenInLink();
}

public static class Eventually
{
    public static async Task TrueAsync(Func<Task<bool>> condition, TimeSpan? timeout = null, string? what = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(20));
        while (!await condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException($"Timed out waiting for {what ?? "condition"}.");
            await Task.Delay(100);
        }
    }
}
