namespace Docsum.Application.Auth;

public record RegisterRequest(string Email, string Password);
public record LoginRequest(string Email, string Password);
public record VerifyEmailRequest(string Token);
public record ResendVerificationRequest(string Email);
public record UserDto(int Id, string Email);
public record ExternalIdentity(string Provider, string ProviderKey, string? Email, bool EmailVerified);
public record AuthOptions(string PublicBaseUrl);
public enum AuthError { None, InvalidCredentials, EmailNotConfirmed, InvalidToken, AlreadyConfirmed, ExternalEmailUnverified }
public record AuthResult(AuthError Error, UserDto? User, string? Message)
{
    public bool Success => Error == AuthError.None;
    public static AuthResult Ok(UserDto user) => new(AuthError.None, user, null);
    public static AuthResult Fail(AuthError error, string message) => new(error, null, message);
}
