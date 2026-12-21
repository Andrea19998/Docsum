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
    IEmailVerificationTokens tokens,
    AuthOptions options)
{
    /// <summary>Length beats complexity rules (NIST SP 800-63B); no "must contain a symbol".</summary>
    public const int MinPasswordLength = 15;
    public const int MaxPasswordLength = 64;

    /// <summary>BCrypt silently ignores everything after 72 bytes, so longer input is rejected instead.</summary>
    public const int MaxPasswordBytes = 72;

    public const string GoogleProvider = "google";

    public const string InvalidCredentialsMessage = "Invalid email or password.";
    public const string BreachedPasswordMessage =
        "This password appears in known data leaks, so attackers try it early. Choose a different one, "
        + "and change it anywhere else you use it.";
    public const string InvalidTokenMessage = "This confirmation link is invalid or has expired. Request a new one.";

    /// <summary>
    /// Returns an input validation error, or null. Null always means "check your inbox", whether or
    /// not the email was already taken, so the form cannot be used to find out who has an account.
    /// </summary>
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
            // An unconfirmed account proves nothing about who owns the address, so the latest sign-up
            // wins. Replacing the hash also invalidates links sent for the previous password.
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

        // Verify even without a user or password, so timing is the same for unknown emails.
        if (!hasher.Verify(req.Password ?? string.Empty, user?.PasswordHash) || user is null)
            return AuthResult.Fail(AuthError.InvalidCredentials, InvalidCredentialsMessage);

        // Only revealed to someone who knows the password.
        if (!user.EmailConfirmed)
            return AuthResult.Fail(AuthError.EmailNotConfirmed,
                "Please confirm your email first. Check your inbox for the link, or request a new one.");

        return AuthResult.Ok(ToDto(user));
    }

    /// <summary>Same silent outcome for unknown, confirmed and Google-only emails.</summary>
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
        var payload = string.IsNullOrWhiteSpace(req.Token) ? null : tokens.Read(req.Token);
        var parts = payload?.Split(':');
        if (parts is not { Length: 2 } || !int.TryParse(parts[0], out var userId))
            return AuthResult.Fail(AuthError.InvalidToken, InvalidTokenMessage);

        var user = await users.GetByIdAsync(userId, ct);
        if (user is null || parts[1] != PasswordFingerprint(user))
            return AuthResult.Fail(AuthError.InvalidToken, InvalidTokenMessage);

        // A link signs in only once. Otherwise anyone who later gets hold of the email
        // could use it as a password-free login for the next 24 hours.
        if (user.EmailConfirmed)
            return AuthResult.Fail(AuthError.AlreadyConfirmed, "Your email is already confirmed. Sign in to continue.");

        user.EmailConfirmed = true;
        await users.SaveAsync(user, ct);
        return AuthResult.Ok(ToDto(user));
    }

    /// <summary>
    /// Signs in with a provider identity. Matching is by provider id; an email is only used to link
    /// an existing account when the provider has verified it.
    /// </summary>
    public async Task<AuthResult> ExternalLoginAsync(ExternalIdentity identity, CancellationToken ct)
    {
        var linked = await users.GetByExternalLoginAsync(identity.Provider, identity.ProviderKey, ct);
        if (linked is not null) return AuthResult.Ok(ToDto(linked));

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
            // Someone registered this address with a password but never proved they own it.
            // Google has now proved who does, so that password must not keep working:
            // otherwise a pre-registered attacker would share the real owner's account.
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

        return AuthResult.Ok(ToDto(user));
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

        // MailAddress also accepts "Name <a@b.c>"; require that the whole input is just the address.
        return MailAddress.TryCreate(address, out var parsed) && parsed.Address == address && address.Contains('.')
            ? address
            : null;
    }

    /// <summary>
    /// Binds a link to the current password hash: changing the password (or a new sign-up for the
    /// same unconfirmed address) makes earlier links useless.
    /// </summary>
    private static string PasswordFingerprint(User user) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(user.PasswordHash ?? string.Empty)))[..16];

    private Task SendVerificationAsync(User user, CancellationToken ct)
    {
        var token = tokens.Create($"{user.Id}:{PasswordFingerprint(user)}");
        var link = $"{BaseUrl}/verify-email?token={Uri.EscapeDataString(token)}";

        return email.SendAsync(user.Email, "Confirm your Docsum account",
            $"""
             Welcome to Docsum!

             Confirm your email address to finish creating your account:
             {link}

             The link expires in 24 hours. If you did not sign up, you can ignore this email.
             """, ct);
    }

    private Task SendAlreadyRegisteredAsync(User user, CancellationToken ct) =>
        email.SendAsync(user.Email, "You already have a Docsum account",
            $"""
             Someone, hopefully you, tried to create a Docsum account with this email address.
             You already have one: sign in at {BaseUrl}/login

             If you usually use "Continue with Google", sign in that way.
             If this was not you, you can ignore this email. Your account has not been changed.
             """, ct);

    private string BaseUrl => options.PublicBaseUrl.TrimEnd('/');

    private static UserDto ToDto(User user) => new(user.Id, user.Email);
}
