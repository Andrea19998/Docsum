using System.Text.RegularExpressions;
using Docsum.Application.Auth;
using Docsum.Application.UnitTests.Fakes;
using Docsum.Domain;

namespace Docsum.Application.UnitTests.Auth;

public class AuthServiceTests
{
    private const string Email = "test@example.com";
    private const string Password = "correct horse battery";

    private readonly FakeUserRepository _users = new();
    private readonly FakePasswordHasher _hasher = new();
    private readonly FakeBreachedPasswordChecker _breached = new();
    private readonly FakeEmailSender _email = new();
    private readonly AuthService _sut;

    public AuthServiceTests()
    {
        _sut = new AuthService(_users, _hasher, _breached, _email, new FakeEmailTokens(),
            new AuthOptions("http://app.test/"));
    }

    private static readonly CancellationToken Ct = CancellationToken.None;

    private static string TokenFrom(SentEmail email) =>
        Uri.UnescapeDataString(Regex.Match(email.Body, @"token=(\S+)").Groups[1].Value);

    private async Task<User> RegisterAndConfirmAsync()
    {
        await _sut.RegisterAsync(new RegisterRequest(Email, Password), Ct);
        await _sut.VerifyEmailAsync(new VerifyEmailRequest(TokenFrom(_email.Sent[^1])), Ct);
        return _users.Users.Single();
    }

    // ---- Register ----

    [Fact]
    public async Task Register_CreatesUnconfirmedUserAndSendsLink()
    {
        var error = await _sut.RegisterAsync(new RegisterRequest("  Test@Example.COM ", Password), Ct);

        Assert.Null(error);
        var user = Assert.Single(_users.Users);
        Assert.Equal(Email, user.Email);
        Assert.Equal("hashed:" + Password, user.PasswordHash);
        Assert.False(user.EmailConfirmed);

        var sent = Assert.Single(_email.Sent);
        Assert.Equal(Email, sent.To);
        Assert.Contains("http://app.test/verify-email?token=", sent.Body);
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("a@b")]
    [InlineData("Name <a@b.com>")]
    [InlineData("")]
    public async Task Register_WithInvalidEmail_Fails(string email)
    {
        var error = await _sut.RegisterAsync(new RegisterRequest(email, Password), Ct);

        Assert.Equal("Enter a valid email address.", error);
        Assert.Empty(_users.Users);
        Assert.Empty(_email.Sent);
    }

    [Fact]
    public async Task Register_WithBreachedPassword_Fails_AndCreatesNothing()
    {
        _breached.Breached.Add(Password);

        var error = await _sut.RegisterAsync(new RegisterRequest(Email, Password), Ct);

        Assert.Equal(AuthService.BreachedPasswordMessage, error);
        Assert.Empty(_users.Users);
        Assert.Empty(_email.Sent);
    }

    [Fact]
    public async Task Register_WithBreachedPassword_AnswersTheSameForATakenEmail()
    {
        await RegisterAndConfirmAsync();
        _email.Sent.Clear();
        const string leaked = "another leaked password";
        _breached.Breached.Add(leaked);

        var error = await _sut.RegisterAsync(new RegisterRequest(Email, leaked), Ct);

        Assert.Equal(AuthService.BreachedPasswordMessage, error);
        Assert.Empty(_email.Sent);
    }

    [Fact]
    public async Task Register_WithTooShortPassword_SkipsTheBreachCheck()
    {
        await _sut.RegisterAsync(new RegisterRequest(Email, "short"), Ct);

        Assert.Equal(0, _breached.Calls);
    }

    [Theory]
    [InlineData("fourteen chars")]
    [InlineData("")]
    public async Task Register_WithShortPassword_Fails(string password)
    {
        var error = await _sut.RegisterAsync(new RegisterRequest(Email, password), Ct);

        Assert.Equal("Use at least 15 characters.", error);
        Assert.Empty(_users.Users);
    }

    [Fact]
    public async Task Register_AcceptsPasswordOfExactlyMinimumLength()
    {
        Assert.Null(await _sut.RegisterAsync(new RegisterRequest(Email, "fifteen chars!!"), Ct));
    }

    [Fact]
    public async Task Register_RejectsPasswordOverBcryptByteLimit()
    {
        var error = await _sut.RegisterAsync(new RegisterRequest(Email, new string('ж', 40)), Ct);

        Assert.Equal("That password is too long. Try a shorter one.", error);
    }

    [Fact]
    public async Task Register_RejectsPasswordOver64Characters()
    {
        var error = await _sut.RegisterAsync(new RegisterRequest(Email, new string('a', 65)), Ct);

        Assert.NotNull(error);
    }

    [Fact]
    public async Task Register_WithConfirmedEmail_LooksTheSameButOnlyNotifiesTheOwner()
    {
        var user = await RegisterAndConfirmAsync();
        _email.Sent.Clear();

        var error = await _sut.RegisterAsync(new RegisterRequest(Email, "someone elses password"), Ct);

        Assert.Null(error);
        Assert.Equal("hashed:" + Password, user.PasswordHash);
        var sent = Assert.Single(_email.Sent);
        Assert.Equal("You already have a Docsum account", sent.Subject);
        Assert.DoesNotContain("token=", sent.Body);
    }

    [Fact]
    public async Task Register_AgainWhileUnconfirmed_ReplacesPasswordAndOldLinkStopsWorking()
    {
        await _sut.RegisterAsync(new RegisterRequest(Email, Password), Ct);
        var oldToken = TokenFrom(_email.Sent[^1]);

        await _sut.RegisterAsync(new RegisterRequest(Email, "a different password"), Ct);

        var user = Assert.Single(_users.Users);
        Assert.Equal("hashed:a different password", user.PasswordHash);
        var stale = await _sut.VerifyEmailAsync(new VerifyEmailRequest(oldToken), Ct);
        Assert.Equal(AuthError.InvalidToken, stale.Error);

        var fresh = await _sut.VerifyEmailAsync(new VerifyEmailRequest(TokenFrom(_email.Sent[^1])), Ct);
        Assert.True(fresh.Success);
    }

    [Fact]
    public async Task Login_AfterConfirming_Succeeds()
    {
        await RegisterAndConfirmAsync();

        var result = await _sut.LoginAsync(new LoginRequest(" TEST@example.com", Password), Ct);

        Assert.True(result.Success);
        Assert.Equal(Email, result.User!.Email);
    }

    [Fact]
    public async Task Login_BeforeConfirming_SaysSoOnlyWithCorrectPassword()
    {
        await _sut.RegisterAsync(new RegisterRequest(Email, Password), Ct);

        var right = await _sut.LoginAsync(new LoginRequest(Email, Password), Ct);
        var wrong = await _sut.LoginAsync(new LoginRequest(Email, "wrong password!!"), Ct);

        Assert.Equal(AuthError.EmailNotConfirmed, right.Error);
        Assert.Equal(AuthError.InvalidCredentials, wrong.Error);
    }

    [Theory]
    [InlineData(Email, "wrong password!!")]
    [InlineData("nobody@example.com", Password)]
    [InlineData("not-an-email", Password)]
    public async Task Login_WithBadCredentials_FailsWithSameMessageAndStillHashes(string email, string password)
    {
        await RegisterAndConfirmAsync();
        var before = _hasher.VerifyCalls;

        var result = await _sut.LoginAsync(new LoginRequest(email, password), Ct);

        Assert.Equal(AuthError.InvalidCredentials, result.Error);
        Assert.Equal(AuthService.InvalidCredentialsMessage, result.Message);
        Assert.Equal(before + 1, _hasher.VerifyCalls);
    }

    [Fact]
    public async Task Login_ToGoogleOnlyAccount_FailsLikeAWrongPassword()
    {
        await _sut.ExternalLoginAsync(new ExternalIdentity("google", "g-1", Email, true), Ct);

        var result = await _sut.LoginAsync(new LoginRequest(Email, Password), Ct);

        Assert.Equal(AuthError.InvalidCredentials, result.Error);
    }

    [Fact]
    public async Task VerifyEmail_ConfirmsAndSignsInOnce()
    {
        await _sut.RegisterAsync(new RegisterRequest(Email, Password), Ct);
        var token = TokenFrom(_email.Sent[^1]);

        var first = await _sut.VerifyEmailAsync(new VerifyEmailRequest(token), Ct);
        var second = await _sut.VerifyEmailAsync(new VerifyEmailRequest(token), Ct);

        Assert.True(first.Success);
        Assert.True(_users.Users.Single().EmailConfirmed);
        Assert.Equal(AuthError.AlreadyConfirmed, second.Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("forged")]
    [InlineData("ConfirmEmail.not-a-payload")]
    [InlineData("ConfirmEmail.999:0000000000000000")]
    public async Task VerifyEmail_WithBadToken_Fails(string token)
    {
        await _sut.RegisterAsync(new RegisterRequest(Email, Password), Ct);

        var result = await _sut.VerifyEmailAsync(new VerifyEmailRequest(token), Ct);

        Assert.Equal(AuthError.InvalidToken, result.Error);
        Assert.False(_users.Users.Single().EmailConfirmed);
    }

    [Fact]
    public async Task ResendVerification_SendsOnlyForUnconfirmedPasswordAccounts()
    {
        await _sut.RegisterAsync(new RegisterRequest(Email, Password), Ct);
        await _sut.ExternalLoginAsync(new ExternalIdentity("google", "g-2", "google@example.com", true), Ct);
        _email.Sent.Clear();

        await _sut.ResendVerificationAsync(new ResendVerificationRequest(Email), Ct);
        await _sut.ResendVerificationAsync(new ResendVerificationRequest("google@example.com"), Ct);
        await _sut.ResendVerificationAsync(new ResendVerificationRequest("nobody@example.com"), Ct);

        var sent = Assert.Single(_email.Sent);
        Assert.Equal(Email, sent.To);
    }

    [Fact]
    public async Task ExternalLogin_NewIdentity_CreatesConfirmedUserWithoutPassword()
    {
        var result = await _sut.ExternalLoginAsync(new ExternalIdentity("google", "g-1", "New@Example.com", true), Ct);

        Assert.True(result.Success);
        var user = Assert.Single(_users.Users);
        Assert.Equal("new@example.com", user.Email);
        Assert.Null(user.PasswordHash);
        Assert.True(user.EmailConfirmed);
        Assert.Equal("g-1", Assert.Single(_users.ExternalLogins).ProviderKey);
    }

    [Fact]
    public async Task ExternalLogin_KnownIdentity_FindsUserEvenIfGoogleEmailChanged()
    {
        await _sut.ExternalLoginAsync(new ExternalIdentity("google", "g-1", Email, true), Ct);

        var result = await _sut.ExternalLoginAsync(new ExternalIdentity("google", "g-1", "renamed@example.com", true), Ct);

        Assert.True(result.Success);
        Assert.Equal(Email, result.User!.Email);
        Assert.Single(_users.Users);
        Assert.Single(_users.ExternalLogins);
    }

    [Fact]
    public async Task ExternalLogin_LinksToConfirmedPasswordAccount_AndPasswordStillWorks()
    {
        var user = await RegisterAndConfirmAsync();

        var result = await _sut.ExternalLoginAsync(new ExternalIdentity("google", "g-1", Email, true), Ct);

        Assert.Equal(user.Id, result.User!.Id);
        Assert.Single(_users.Users);
        Assert.True((await _sut.LoginAsync(new LoginRequest(Email, Password), Ct)).Success);
    }

    [Fact]
    public async Task ExternalLogin_TakesOverUnconfirmedAccount_AndRemovesSquattersPassword()
    {
        await _sut.RegisterAsync(new RegisterRequest(Email, "attackers password"), Ct);
        var attackersLink = TokenFrom(_email.Sent[^1]);

        var result = await _sut.ExternalLoginAsync(new ExternalIdentity("google", "g-1", Email, true), Ct);

        Assert.True(result.Success);
        var user = Assert.Single(_users.Users);
        Assert.Null(user.PasswordHash);
        Assert.True(user.EmailConfirmed);
        Assert.False((await _sut.LoginAsync(new LoginRequest(Email, "attackers password"), Ct)).Success);
        Assert.False((await _sut.VerifyEmailAsync(new VerifyEmailRequest(attackersLink), Ct)).Success);
    }

    [Theory]
    [InlineData("someone@example.com", false)]
    [InlineData(null, true)]
    public async Task ExternalLogin_WithoutVerifiedEmail_Fails(string? email, bool verified)
    {
        var result = await _sut.ExternalLoginAsync(new ExternalIdentity("google", "g-1", email, verified), Ct);

        Assert.Equal(AuthError.ExternalEmailUnverified, result.Error);
        Assert.Empty(_users.Users);
    }

    [Fact]
    public async Task ExternalLogin_UnverifiedEmail_NeverLinksToExistingAccount()
    {
        var user = await RegisterAndConfirmAsync();

        var result = await _sut.ExternalLoginAsync(new ExternalIdentity("google", "g-evil", Email, false), Ct);

        Assert.False(result.Success);
        Assert.Empty(_users.ExternalLogins);
        Assert.Equal("hashed:" + Password, user.PasswordHash);
    }

    private const string NewPassword = "a brand new password";

    private async Task<string> RequestResetTokenAsync(string email = Email)
    {
        await _sut.RequestPasswordResetAsync(new ForgotPasswordRequest(email), Ct);
        Assert.Equal("Reset your Docsum password", _email.Sent[^1].Subject);
        return TokenFrom(_email.Sent[^1]);
    }

    [Fact]
    public async Task RequestPasswordReset_SendsLinkToTheOwner_AndChangesNothing()
    {
        var user = await RegisterAndConfirmAsync();
        _email.Sent.Clear();

        await _sut.RequestPasswordResetAsync(new ForgotPasswordRequest(" TEST@example.com "), Ct);

        var sent = Assert.Single(_email.Sent);
        Assert.Equal(Email, sent.To);
        Assert.Contains("http://app.test/reset-password?token=", sent.Body);
        Assert.Equal("hashed:" + Password, user.PasswordHash);
    }

    [Theory]
    [InlineData("nobody@example.com")]
    [InlineData("not-an-email")]
    [InlineData("")]
    public async Task RequestPasswordReset_ForUnknownAddress_SendsNothing(string email)
    {
        await RegisterAndConfirmAsync();
        _email.Sent.Clear();

        await _sut.RequestPasswordResetAsync(new ForgotPasswordRequest(email), Ct);

        Assert.Empty(_email.Sent);
    }

    [Fact]
    public async Task ResetPassword_ReplacesPassword_SignsIn_AndNotifiesTheOwner()
    {
        await RegisterAndConfirmAsync();
        var token = await RequestResetTokenAsync();

        var result = await _sut.ResetPasswordAsync(new ResetPasswordRequest(token, NewPassword), Ct);

        Assert.True(result.Success);
        Assert.Equal(Email, result.User!.Email);
        Assert.False((await _sut.LoginAsync(new LoginRequest(Email, Password), Ct)).Success);
        Assert.True((await _sut.LoginAsync(new LoginRequest(Email, NewPassword), Ct)).Success);
        Assert.Equal("Your Docsum password was changed", _email.Sent[^1].Subject);
        Assert.DoesNotContain("token=", _email.Sent[^1].Body);
    }

    [Fact]
    public async Task ResetPassword_InvalidatesEveryOlderLink()
    {
        await RegisterAndConfirmAsync();
        var first = await RequestResetTokenAsync();
        var second = await RequestResetTokenAsync();
        await _sut.ResetPasswordAsync(new ResetPasswordRequest(second, NewPassword), Ct);

        var again = await _sut.ResetPasswordAsync(new ResetPasswordRequest(second, "attackers password"), Ct);
        var older = await _sut.ResetPasswordAsync(new ResetPasswordRequest(first, "attackers password"), Ct);

        Assert.Equal(AuthError.InvalidToken, again.Error);
        Assert.Equal(AuthError.InvalidToken, older.Error);
        Assert.Equal("hashed:" + NewPassword, _users.Users.Single().PasswordHash);
    }

    [Theory]
    [InlineData("")]
    [InlineData("forged")]
    [InlineData("ResetPassword.not-a-payload")]
    [InlineData("ResetPassword.999:0000000000000000")]
    public async Task ResetPassword_WithBadToken_Fails_WithoutCheckingThePassword(string token)
    {
        var user = await RegisterAndConfirmAsync();
        var calls = _breached.Calls;

        var result = await _sut.ResetPasswordAsync(new ResetPasswordRequest(token, NewPassword), Ct);

        Assert.Equal(AuthError.InvalidToken, result.Error);
        Assert.Equal("hashed:" + Password, user.PasswordHash);
        Assert.Equal(calls, _breached.Calls);
    }

    [Fact]
    public async Task ConfirmationAndResetLinks_AreNotInterchangeable()
    {
        await _sut.RegisterAsync(new RegisterRequest(Email, Password), Ct);
        var confirmToken = TokenFrom(_email.Sent[^1]);
        var resetToken = await RequestResetTokenAsync();

        var reset = await _sut.ResetPasswordAsync(new ResetPasswordRequest(confirmToken, NewPassword), Ct);
        var confirm = await _sut.VerifyEmailAsync(new VerifyEmailRequest(resetToken), Ct);

        Assert.Equal(AuthError.InvalidToken, reset.Error);
        Assert.Equal(AuthError.InvalidToken, confirm.Error);
    }

    [Theory]
    [InlineData("too short")]
    [InlineData("known leaked password")]
    public async Task ResetPassword_WithRejectedPassword_KeepsTheLinkUsable(string rejected)
    {
        await RegisterAndConfirmAsync();
        _breached.Breached.Add("known leaked password");
        var token = await RequestResetTokenAsync();

        var refused = await _sut.ResetPasswordAsync(new ResetPasswordRequest(token, rejected), Ct);
        var retried = await _sut.ResetPasswordAsync(new ResetPasswordRequest(token, NewPassword), Ct);

        Assert.Equal(AuthError.PasswordRejected, refused.Error);
        Assert.True(retried.Success);
    }

    [Fact]
    public async Task ResetPassword_OnUnconfirmedAccount_ConfirmsIt_AndKillsTheOldConfirmationLink()
    {
        await _sut.RegisterAsync(new RegisterRequest(Email, "attackers password"), Ct);
        var confirmToken = TokenFrom(_email.Sent[^1]);
        var resetToken = await RequestResetTokenAsync();

        Assert.True((await _sut.ResetPasswordAsync(new ResetPasswordRequest(resetToken, NewPassword), Ct)).Success);

        Assert.True((await _sut.LoginAsync(new LoginRequest(Email, NewPassword), Ct)).Success);
        Assert.False((await _sut.LoginAsync(new LoginRequest(Email, "attackers password"), Ct)).Success);
        Assert.Equal(AuthError.InvalidToken,
            (await _sut.VerifyEmailAsync(new VerifyEmailRequest(confirmToken), Ct)).Error);
    }

    [Fact]
    public async Task ResetPassword_OnGoogleOnlyAccount_AddsAPassword_AndGoogleStillWorks()
    {
        var google = new ExternalIdentity("google", "g-1", Email, true);
        await _sut.ExternalLoginAsync(google, Ct);
        var token = await RequestResetTokenAsync();

        Assert.True((await _sut.ResetPasswordAsync(new ResetPasswordRequest(token, NewPassword), Ct)).Success);

        Assert.True((await _sut.LoginAsync(new LoginRequest(Email, NewPassword), Ct)).Success);
        Assert.True((await _sut.ExternalLoginAsync(google, Ct)).Success);
        Assert.Single(_users.Users);
    }

    [Fact]
    public async Task Session_IsValidUntilThePasswordChanges()
    {
        var user = await RegisterAndConfirmAsync();
        var before = (await _sut.LoginAsync(new LoginRequest(Email, Password), Ct)).SessionStamp;
        Assert.True(await _sut.IsSessionValidAsync(user.Id, before, Ct));

        var after = (await _sut.ResetPasswordAsync(
            new ResetPasswordRequest(await RequestResetTokenAsync(), NewPassword), Ct)).SessionStamp;

        Assert.False(await _sut.IsSessionValidAsync(user.Id, before, Ct));
        Assert.True(await _sut.IsSessionValidAsync(user.Id, after, Ct));
        Assert.False(await _sut.IsSessionValidAsync(user.Id, null, Ct));
        Assert.False(await _sut.IsSessionValidAsync(999, after, Ct));
    }
}
