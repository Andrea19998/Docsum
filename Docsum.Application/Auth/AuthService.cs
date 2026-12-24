using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Docsum.Application.Abstractions;
using Docsum.Domain;

namespace Docsum.Application.Auth;

public class AuthService(
    IUserRepository users,
    IPasswordHasher hasher,
    IBreachedPasswordChecker breachedPasswords,
    IEmailSender email,
    IEmailTokens tokens,
    AuthOptions options)
{
    public const int MinPasswordLength = 15;
    public const int MaxPasswordLength = 64;

    public const int MaxPasswordBytes = 72;

    public const string GoogleProvider = "google";

    public const string InvalidCredentialsMessage = "Invalid email or password.";
    public const string BreachedPasswordMessage =
        "This password appears in known data leaks, so attackers try it early. Choose a different one, "
        + "and change it anywhere else you use it.";
    public const string InvalidTokenMessage = "This confirmation link is invalid or has expired. Request a new one.";
    public const string InvalidResetTokenMessage =
        "This link is invalid, has expired or was already used. Request a new one.";

    public async Task<string?> RegisterAsync(RegisterRequest req, CancellationToken ct)
    {
        var address = NormalizeEmail(req.Email);
        if (address is null) return "Enter a valid email address.";

        var passwordError = ValidatePassword(req.Password);
        if (passwordError is not null) return passwordError;

        if (await breachedPasswords.IsBreachedAsync(req.Password, ct)) return BreachedPasswordMessage;

        var existing = await users.GetByEmailAsync(address, ct);
        if (existing is { EmailConfirmed: true })
        {
            await SendAlreadyRegisteredAsync(existing, ct);
            return null;
        }

        if (existing is not null)
        {
            existing.PasswordHash = hasher.Hash(req.Password);
            await users.SaveAsync(existing, ct);
            await SendVerificationAsync(existing, ct);
            return null;
        }

        var user = new User { Email = address, PasswordHash = hasher.Hash(req.Password) };
        await users.AddAsync(user, ct);
        await SendVerificationAsync(user, ct);
        return null;
    }

    public async Task<AuthResult> LoginAsync(LoginRequest req, CancellationToken ct)
    {
        var address = NormalizeEmail(req.Email);
        var user = address is null ? null : await users.GetByEmailAsync(address, ct);

        if (!hasher.Verify(req.Password ?? string.Empty, user?.PasswordHash) || user is null)
            return AuthResult.Fail(AuthError.InvalidCredentials, InvalidCredentialsMessage);

        if (!user.EmailConfirmed)
            return AuthResult.Fail(AuthError.EmailNotConfirmed,
                "Please confirm your email first. Check your inbox for the link, or request a new one.");

        return SignedIn(user);
    }

    public async Task ResendVerificationAsync(ResendVerificationRequest req, CancellationToken ct)
    {
        var address = NormalizeEmail(req.Email);
        if (address is null) return;

        var user = await users.GetByEmailAsync(address, ct);
        if (user is { EmailConfirmed: false, PasswordHash: not null })
            await SendVerificationAsync(user, ct);
    }

    public async Task<AuthResult> VerifyEmailAsync(VerifyEmailRequest req, CancellationToken ct)
    {
        var user = await FindByTokenAsync(EmailTokenPurpose.ConfirmEmail, req.Token, ct);
        if (user is null) return AuthResult.Fail(AuthError.InvalidToken, InvalidTokenMessage);

        if (user.EmailConfirmed)
            return AuthResult.Fail(AuthError.AlreadyConfirmed, "Your email is already confirmed. Sign in to continue.");

        user.EmailConfirmed = true;
        await users.SaveAsync(user, ct);
        return SignedIn(user);
    }

    public async Task RequestPasswordResetAsync(ForgotPasswordRequest req, CancellationToken ct)
    {
        var address = NormalizeEmail(req.Email);
        if (address is null) return;

        var user = await users.GetByEmailAsync(address, ct);
        if (user is not null) await SendPasswordResetAsync(user, ct);
    }

    public async Task<AuthResult> ResetPasswordAsync(ResetPasswordRequest req, CancellationToken ct)
    {
        var user = await FindByTokenAsync(EmailTokenPurpose.ResetPassword, req.Token, ct);
        if (user is null) return AuthResult.Fail(AuthError.InvalidToken, InvalidResetTokenMessage);

        var passwordError = ValidatePassword(req.Password);
        if (passwordError is not null) return AuthResult.Fail(AuthError.PasswordRejected, passwordError);

        if (await breachedPasswords.IsBreachedAsync(req.Password, ct))
            return AuthResult.Fail(AuthError.PasswordRejected, BreachedPasswordMessage);

        user.PasswordHash = hasher.Hash(req.Password);
        user.EmailConfirmed = true;
        await users.SaveAsync(user, ct);
        await SendPasswordChangedAsync(user, ct);
        return SignedIn(user);
    }

    public async Task<bool> IsSessionValidAsync(int userId, string? sessionStamp, CancellationToken ct)
    {
        var user = await users.GetByIdAsync(userId, ct);
        return user is not null && sessionStamp == PasswordFingerprint(user);
    }

    public async Task<AuthResult> ExternalLoginAsync(ExternalIdentity identity, CancellationToken ct)
    {
        var linked = await users.GetByExternalLoginAsync(identity.Provider, identity.ProviderKey, ct);
        if (linked is not null) return SignedIn(linked);

        var address = NormalizeEmail(identity.Email);
        if (address is null || !identity.EmailVerified)
            return AuthResult.Fail(AuthError.ExternalEmailUnverified,
                "Your Google account has no verified email address.");

        var user = await users.GetByEmailAsync(address, ct);
        if (user is null)
        {
            user = new User { Email = address, EmailConfirmed = true };
            await users.AddAsync(user, ct);
        }
        else if (!user.EmailConfirmed)
        {
            user.PasswordHash = null;
            user.EmailConfirmed = true;
            await users.SaveAsync(user, ct);
        }

        await users.AddExternalLoginAsync(new ExternalLogin
        {
            UserId = user.Id,
            Provider = identity.Provider,
            ProviderKey = identity.ProviderKey
        }, ct);

        return SignedIn(user);
    }

    public static string? ValidatePassword(string? password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
            return $"Use at least {MinPasswordLength} characters.";
        if (password.Length > MaxPasswordLength || Encoding.UTF8.GetByteCount(password) > MaxPasswordBytes)
            return "That password is too long. Try a shorter one.";
        return null;
    }

    internal static string? NormalizeEmail(string? input)
    {
        var address = input?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(address) || address.Length > 254) return null;

        return MailAddress.TryCreate(address, out var parsed) && parsed.Address == address && address.Contains('.')
            ? address
            : null;
    }

    private async Task<User?> FindByTokenAsync(EmailTokenPurpose purpose, string? token, CancellationToken ct)
    {
        var payload = string.IsNullOrWhiteSpace(token) ? null : tokens.Read(purpose, token);
        var parts = payload?.Split(':');
        if (parts is not { Length: 2 } || !int.TryParse(parts[0], out var userId)) return null;

        var user = await users.GetByIdAsync(userId, ct);
        return user is not null && parts[1] == PasswordFingerprint(user) ? user : null;
    }

    private string CreateLink(EmailTokenPurpose purpose, string path, User user)
    {
        var token = tokens.Create(purpose, $"{user.Id}:{PasswordFingerprint(user)}");
        return $"{BaseUrl}/{path}?token={Uri.EscapeDataString(token)}";
    }

    private static string PasswordFingerprint(User user) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(user.PasswordHash ?? string.Empty)))[..16];

    private Task SendVerificationAsync(User user, CancellationToken ct)
    {
        var link = CreateLink(EmailTokenPurpose.ConfirmEmail, "verify-email", user);

        return email.SendAsync(user.Email, "Confirm your Docsum account",
            $"""
             Welcome to Docsum!

             Confirm your email address to finish creating your account:
             {link}

             The link expires in 24 hours. If you did not sign up, you can ignore this email.
             """, ct);
    }

    private Task SendPasswordResetAsync(User user, CancellationToken ct)
    {
        var link = CreateLink(EmailTokenPurpose.ResetPassword, "reset-password", user);

        return email.SendAsync(user.Email, "Reset your Docsum password",
            $"""
             Someone, hopefully you, asked to reset the password of your Docsum account.

             Choose a new password here:
             {link}

             The link expires in 1 hour and works once. If you usually use "Continue with Google", that keeps
             working, with or without a password.
             If this was not you, you can ignore this email. Your account has not been changed.
             """, ct);
    }

    private Task SendPasswordChangedAsync(User user, CancellationToken ct) =>
        email.SendAsync(user.Email, "Your Docsum password was changed",
            $"""
             The password of your Docsum account was just changed, and all other devices were signed out.

             If this was you, there is nothing else to do.
             If this was not you, choose a new password right away at {BaseUrl}/forgot-password
             and check who else can read your emails.
             """, ct);

    private Task SendAlreadyRegisteredAsync(User user, CancellationToken ct) =>
        email.SendAsync(user.Email, "You already have a Docsum account",
            $"""
             Someone, hopefully you, tried to create a Docsum account with this email address.
             You already have one: sign in at {BaseUrl}/login

             If you usually use "Continue with Google", sign in that way.
             If you forgot your password, choose a new one at {BaseUrl}/forgot-password
             If this was not you, you can ignore this email. Your account has not been changed.
             """, ct);

    private string BaseUrl => options.PublicBaseUrl.TrimEnd('/');

    private static AuthResult SignedIn(User user) =>
        AuthResult.Ok(new UserDto(user.Id, user.Email), PasswordFingerprint(user));
}
