namespace Docsum.Application.Auth;

public record RegisterRequest(string Email, string Password);
public record LoginRequest(string Email, string Password);
public record VerifyEmailRequest(string Token);
public record ResendVerificationRequest(string Email);
public record ForgotPasswordRequest(string Email);
public record ResetPasswordRequest(string Token, string Password);
public record UserDto(int Id, string Email);
public record ExternalIdentity(string Provider, string ProviderKey, string? Email, bool EmailVerified);
public record AuthOptions(string PublicBaseUrl);
public enum AuthError
{
    None,
    InvalidCredentials,
    EmailNotConfirmed,
    InvalidToken,
    AlreadyConfirmed,
    PasswordRejected,
    ExternalEmailUnverified
}
public record AuthResult(AuthError Error, UserDto? User, string? Message, string? SessionStamp)
{
    public bool Success => Error == AuthError.None;
    public static AuthResult Ok(UserDto user, string sessionStamp) => new(AuthError.None, user, null, sessionStamp);
    public static AuthResult Fail(AuthError error, string message) => new(error, null, message, null);
}
