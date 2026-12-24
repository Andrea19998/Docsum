using System.Net;
using System.Net.Http.Json;
using Docsum.IntegrationTests.Infrastructure;

namespace Docsum.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public class AuthFlowTests(PostgresContainer postgres) : IAsyncLifetime
{
    private DocsumApp _app = null!;

    public async Task InitializeAsync() => _app = await DocsumApp.StartAsync(postgres);
    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task Register_ConfirmEmail_SignIn_SignOut()
    {
        const string email = "anna@example.com";
        var browser = _app.CreateBrowser();

        var register = await browser.PostAsJsonAsync("/api/auth/register", new { email, password = DocsumApp.Password });
        Assert.Equal(HttpStatusCode.Accepted, register.StatusCode);

        var early = await browser.PostAsJsonAsync("/api/auth/login", new { email, password = DocsumApp.Password });
        Assert.Equal(HttpStatusCode.Forbidden, early.StatusCode);
        Assert.Contains("email_not_confirmed", await early.Content.ReadAsStringAsync());

        var verify = await browser.PostAsJsonAsync("/api/auth/verify-email", new { token = _app.ConfirmationTokenFor(email) });
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        var cookie = Assert.Single(verify.Headers.GetValues("Set-Cookie"), c => c.StartsWith("auth_token="));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);

        var me = await browser.GetFromJsonAsync<MeResponse>("/api/auth/me");
        Assert.Equal(email, me!.Email);

        Assert.Equal(HttpStatusCode.NoContent, (await browser.PostAsync("/api/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/auth/me")).StatusCode);

        var login = await browser.PostAsJsonAsync("/api/auth/login", new { email, password = DocsumApp.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task BreachedPassword_IsRejected_WithoutCreatingAnAccount()
    {
        const string email = "finn@example.com";

        var response = await _app.CreateBrowser().PostAsJsonAsync("/api/auth/register",
            new { email, password = FixedBreachedPasswordChecker.BreachedPassword });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("known data leaks", await response.Content.ReadAsStringAsync());
        Assert.Empty(_app.Emails.Sent);
        await using var db = _app.CreateDbContext();
        Assert.DoesNotContain(db.Users, u => u.Email == email);
    }

    [Fact]
    public async Task ConfirmationLink_WorksOnlyOnce()
    {
        const string email = "ben@example.com";
        var browser = _app.CreateBrowser();
        await browser.PostAsJsonAsync("/api/auth/register", new { email, password = DocsumApp.Password });
        var token = _app.ConfirmationTokenFor(email);

        await browser.PostAsJsonAsync("/api/auth/verify-email", new { token });
        var again = await _app.CreateBrowser().PostAsJsonAsync("/api/auth/verify-email", new { token });

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task RegisteringATakenEmail_LooksTheSame_ButEmailsTheOwner()
    {
        const string email = "carla@example.com";
        await _app.SignedInBrowserAsync(email);

        var stranger = _app.CreateBrowser();
        var response = await stranger.PostAsJsonAsync("/api/auth/register",
            new { email, password = "some other long password" });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Contains("Check your inbox", await response.Content.ReadAsStringAsync());
        Assert.Contains(_app.Emails.Sent, m => m.To == email && m.Subject == "You already have a Docsum account");
    }

    [Fact]
    public async Task WrongPassword_AndUnknownEmail_GetTheSameAnswer()
    {
        await _app.SignedInBrowserAsync("dora@example.com");
        var browser = _app.CreateBrowser();

        var wrongPassword = await browser.PostAsJsonAsync("/api/auth/login",
            new { email = "dora@example.com", password = "not the right password" });
        var unknownEmail = await browser.PostAsJsonAsync("/api/auth/login",
            new { email = "nobody@example.com", password = "not the right password" });

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        Assert.Equal(await wrongPassword.Content.ReadAsStringAsync(), await unknownEmail.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task PasswordGuessing_IsRateLimited()
    {
        var browser = _app.CreateBrowser();
        var guess = new { email = "eva@example.com", password = "guess guess guess guess" };

        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await browser.PostAsJsonAsync("/api/auth/login", guess)).StatusCode);

        var blocked = await browser.PostAsJsonAsync("/api/auth/login", guess);
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.Contains("Too many attempts", await blocked.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task PasswordReset_SignsInHere_AndSignsOutEverywhereElse()
    {
        const string email = "gina@example.com";
        const string newPassword = "a completely new password";
        var otherDevice = await _app.SignedInBrowserAsync(email);
        Assert.Equal(HttpStatusCode.OK, (await otherDevice.GetAsync("/api/auth/me")).StatusCode);

        var browser = _app.CreateBrowser();
        var forgot = await browser.PostAsJsonAsync("/api/auth/forgot-password", new { email });
        Assert.Equal(HttpStatusCode.Accepted, forgot.StatusCode);
        var token = _app.PasswordResetTokenFor(email);

        var leaked = await browser.PostAsJsonAsync("/api/auth/reset-password",
            new { token, password = FixedBreachedPasswordChecker.BreachedPassword });
        Assert.Equal(HttpStatusCode.BadRequest, leaked.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await otherDevice.GetAsync("/api/auth/me")).StatusCode);

        var reset = await browser.PostAsJsonAsync("/api/auth/reset-password", new { token, password = newPassword });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.DoesNotContain("stamp", await reset.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/api/auth/me")).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await otherDevice.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await otherDevice.GetAsync("/api/documents")).StatusCode);

        var again = await _app.CreateBrowser().PostAsJsonAsync("/api/auth/reset-password", new { token, password = newPassword });
        Assert.Equal(HttpStatusCode.Gone, again.StatusCode);

        var oldLogin = await otherDevice.PostAsJsonAsync("/api/auth/login", new { email, password = DocsumApp.Password });
        var newLogin = await otherDevice.PostAsJsonAsync("/api/auth/login", new { email, password = newPassword });
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await otherDevice.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task ForgotPassword_AnswersTheSame_ForKnownAndUnknownAddresses()
    {
        await _app.SignedInBrowserAsync("hugo@example.com");
        var browser = _app.CreateBrowser();

        var known = await browser.PostAsJsonAsync("/api/auth/forgot-password", new { email = "hugo@example.com" });
        var unknown = await browser.PostAsJsonAsync("/api/auth/forgot-password", new { email = "nobody@example.com" });

        Assert.Equal(known.StatusCode, unknown.StatusCode);
        Assert.Equal(await known.Content.ReadAsStringAsync(), await unknown.Content.ReadAsStringAsync());
        Assert.DoesNotContain(_app.Emails.Sent, m => m.To == "nobody@example.com");
    }

    private record MeResponse(string Email);
}
