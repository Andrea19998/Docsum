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

/// <summary>
/// The real API (controllers, auth cookies, rate limiting, EF Core, background workers) running in
/// memory against its own PostgreSQL database. Only the outside world is faked: email, AI and OCR.
/// </summary>
public sealed partial class DocsumApp(string connectionString) : WebApplicationFactory<Program>
{
    public string ConnectionString { get; } = connectionString;
    public string StoragePath { get; } = Path.Combine(Path.GetTempPath(), $"docsum-it-{Guid.NewGuid():N}");
    public CapturingEmailSender Emails { get; } = new();
    public ControllableVisionReader Vision { get; } = new();
    public LogCapture Logs { get; } = new();

    /// <summary>Applies all migrations to a fresh database, then starts the app.</summary>
    public static async Task<DocsumApp> StartAsync(PostgresContainer postgres)
    {
        var app = new DocsumApp(await postgres.CreateDatabaseAsync());
        // Migrate before the workers start polling, so they never see a missing table.
        await using (var db = app.CreateDbContext())
            await db.Database.MigrateAsync();
        return app;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Not "Development": user secrets (real API keys, Google) are not loaded and cookies are Secure-only,
        // as in production. Clients therefore use https://localhost.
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
            services.AddSingleton<IVisionReader>(Vision);
        });
    }

    public AppDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(ConnectionString).Options);

    /// <summary>A browser-like client: keeps its own cookies, does not follow redirects.</summary>
    public HttpClient CreateBrowser() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
        HandleCookies = true
    });

    public const string Password = "correct horse battery staple";

    /// <summary>Registers, confirms the email via the link from the confirmation email, and stays signed in.</summary>
    public async Task<HttpClient> SignedInBrowserAsync(string email)
    {
        var browser = CreateBrowser();
        (await browser.PostAsJsonAsync("/api/auth/register", new { email, password = Password }))
            .EnsureSuccessStatusCode();
        (await browser.PostAsJsonAsync("/api/auth/verify-email", new { token = ConfirmationTokenFor(email) }))
            .EnsureSuccessStatusCode();
        return browser;
    }

    public string ConfirmationTokenFor(string email)
    {
        var mail = Emails.Sent.Last(m => m.To == email && m.Subject == "Confirm your Docsum account");
        return Uri.UnescapeDataString(TokenInLink().Match(mail.Body).Groups[1].Value);
    }

    /// <summary>Waits for a background worker to log a message containing <paramref name="text"/>.</summary>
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

    [GeneratedRegex(@"verify-email\?token=([^\s""<]+)")]
    private static partial Regex TokenInLink();
}

public static class Eventually
{
    /// <summary>Polls until the condition holds; the background workers poll every few seconds.</summary>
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
