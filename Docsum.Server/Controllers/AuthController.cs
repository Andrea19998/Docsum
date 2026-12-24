using System.Security.Claims;
using Docsum.Application.Auth;
using Docsum.Server.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Docsum.Server.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(AuthService auth, IConfiguration config) : ControllerBase
{
    private const string CheckInboxMessage =
        "Check your inbox. If the address can be used, we've sent you a link to continue.";

    [HttpGet("providers")]
    public IActionResult Providers() => Ok(new { google = GoogleAuth.IsConfigured(config) });

    [EnableRateLimiting(AuthRateLimits.Policy)]
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest req, CancellationToken ct)
    {
        var error = await auth.RegisterAsync(req, ct);
        return error is null
            ? Accepted(new { message = CheckInboxMessage })
            : BadRequest(new { error });
    }

    [EnableRateLimiting(AuthRateLimits.Policy)]
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest req, CancellationToken ct)
    {
        var result = await auth.LoginAsync(req, ct);
        return result.Error switch
        {
            AuthError.None => await SignInAsync(result),
            AuthError.EmailNotConfirmed => StatusCode(403, new { error = result.Message, code = "email_not_confirmed" }),
            _ => Unauthorized(new { error = result.Message })
        };
    }

    [EnableRateLimiting(AuthRateLimits.Policy)]
    [HttpPost("verify-email")]
    public async Task<IActionResult> VerifyEmail(VerifyEmailRequest req, CancellationToken ct)
    {
        var result = await auth.VerifyEmailAsync(req, ct);
        return result.Error switch
        {
            AuthError.None => await SignInAsync(result),
            AuthError.AlreadyConfirmed => Conflict(new { error = result.Message, code = "already_confirmed" }),
            _ => BadRequest(new { error = result.Message })
        };
    }

    [EnableRateLimiting(AuthRateLimits.Policy)]
    [HttpPost("resend-verification")]
    public async Task<IActionResult> ResendVerification(ResendVerificationRequest req, CancellationToken ct)
    {
        await auth.ResendVerificationAsync(req, ct);
        return Accepted(new { message = CheckInboxMessage });
    }

    [EnableRateLimiting(AuthRateLimits.Policy)]
    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest req, CancellationToken ct)
    {
        await auth.RequestPasswordResetAsync(req, ct);
        return Accepted(new { message = CheckInboxMessage });
    }

    [EnableRateLimiting(AuthRateLimits.Policy)]
    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest req, CancellationToken ct)
    {
        var result = await auth.ResetPasswordAsync(req, ct);
        return result.Error switch
        {
            AuthError.None => await SignInAsync(result),
            AuthError.InvalidToken => StatusCode(410, new { error = result.Message, code = "invalid_link" }),
            _ => BadRequest(new { error = result.Message })
        };
    }

    [HttpGet("external/google")]
    public IActionResult Google()
    {
        if (!GoogleAuth.IsConfigured(config)) return NotFound();

        var properties = new GoogleChallengeProperties
        {
            RedirectUri = Url.Action(nameof(ExternalCallback)),
            Prompt = "select_account"
        };
        return Challenge(properties, GoogleAuth.Scheme);
    }

    [HttpGet("external/callback")]
    public async Task<IActionResult> ExternalCallback(CancellationToken ct)
    {
        if (!GoogleAuth.IsConfigured(config)) return NotFound();

        var external = await HttpContext.AuthenticateAsync(GoogleAuth.ExternalCookieScheme);
        await HttpContext.SignOutAsync(GoogleAuth.ExternalCookieScheme);

        var subject = external.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!external.Succeeded || string.IsNullOrEmpty(subject))
            return Redirect("/login?error=google_failed");

        var result = await auth.ExternalLoginAsync(new ExternalIdentity(
            AuthService.GoogleProvider,
            subject,
            external.Principal!.FindFirstValue(ClaimTypes.Email),
            external.Principal.FindFirstValue(GoogleAuth.EmailVerifiedClaim) == "true"), ct);

        if (!result.Success) return Redirect("/login?error=google_unverified");

        await SignInPrincipalAsync(result);
        return Redirect("/");
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync();
        return NoContent();
    }

    [Authorize]
    [HttpGet("me")]
    public IActionResult Me() =>
        Ok(new { email = User.FindFirstValue(ClaimTypes.Email) });

    private async Task<IActionResult> SignInAsync(AuthResult result)
    {
        await SignInPrincipalAsync(result);
        return Ok(result.User);
    }

    private Task SignInPrincipalAsync(AuthResult result)
    {
        var user = result.User!;
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(SessionValidation.StampClaim, result.SessionStamp!)
        };
        var principal = new ClaimsPrincipal(
            new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));

        return HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);
    }
}
