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
            AuthError.None => await SignInAsync(result.User!),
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
            AuthError.None => await SignInAsync(result.User!),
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

    /// <summary>Full-page navigation target of the "Continue with Google" link.</summary>
    [HttpGet("external/google")]
    public IActionResult Google()
    {
        if (!GoogleAuth.IsConfigured(config)) return NotFound();

        var properties = new GoogleChallengeProperties
        {
            RedirectUri = Url.Action(nameof(ExternalCallback)),
            // Always show Google's account picker, even with one signed-in account, so people with
            // several Google accounts see which one they're using instead of landing in the wrong library.
            Prompt = "select_account"
        };
        return Challenge(properties, GoogleAuth.Scheme);
    }

    /// <summary>Google sends the user here (via the OAuth handler) once they've signed in there.</summary>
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

        await SignInPrincipalAsync(result.User!);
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

    private async Task<IActionResult> SignInAsync(UserDto user)
    {
        await SignInPrincipalAsync(user);
        return Ok(user);
    }

    private Task SignInPrincipalAsync(UserDto user)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Email, user.Email)
        };
        var principal = new ClaimsPrincipal(
            new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));

        return HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);
    }
}
