using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;

namespace Docsum.Server.Auth;

public static class AuthRateLimits
{
    public const string Policy = "auth";
}

/// <summary>
/// "Continue with Google". The OAuth handler does the protocol work (state, PKCE, correlation
/// cookie) and drops the result in a short-lived "external" cookie; AuthController.ExternalCallback
/// turns that into a normal Docsum session. Google's tokens never reach the browser app.
/// </summary>
public static class GoogleAuth
{
    public const string Scheme = "Google";
    public const string ExternalCookieScheme = "External";
    public const string EmailVerifiedClaim = "email_verified";

    /// <summary>Must go through the Vite proxy (/api), so the cookies land on the app's origin.</summary>
    public const string CallbackPath = "/api/auth/external/google/signin";

    public static bool IsConfigured(IConfiguration config) =>
        !string.IsNullOrWhiteSpace(config["Authentication:Google:ClientId"]) &&
        !string.IsNullOrWhiteSpace(config["Authentication:Google:ClientSecret"]);

    public static AuthenticationBuilder AddGoogleIfConfigured(
        this AuthenticationBuilder builder, IConfiguration config, IWebHostEnvironment env)
    {
        if (!IsConfigured(config)) return builder;

        var secure = env.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;

        builder.AddCookie(ExternalCookieScheme, options =>
        {
            options.Cookie.Name = "external_auth";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = secure;
            options.ExpireTimeSpan = TimeSpan.FromMinutes(5);
        });

        builder.AddGoogle(Scheme, options =>
        {
            options.ClientId = config["Authentication:Google:ClientId"]!;
            options.ClientSecret = config["Authentication:Google:ClientSecret"]!;
            options.SignInScheme = ExternalCookieScheme;
            options.CallbackPath = CallbackPath;
            options.UsePkce = true;

            // Google returns with a top-level GET redirect, which Lax cookies survive.
            // (The default, SameSite=None, is dropped by browsers on plain-http localhost.)
            options.CorrelationCookie.SameSite = SameSiteMode.Lax;
            options.CorrelationCookie.SecurePolicy = secure;

            options.Events.OnCreatingTicket = ctx =>
            {
                // Read the id and verified flag straight from the profile JSON, whichever field names
                // the userinfo endpoint version uses (v2: id/verified_email, v3: sub/email_verified).
                var identity = (ClaimsIdentity)ctx.Principal!.Identity!;
                var profile = ctx.User;

                var subject = ReadString(profile, "sub") ?? ReadString(profile, "id");
                if (subject is not null && identity.FindFirst(ClaimTypes.NameIdentifier) is null)
                    identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, subject));

                var verified = ReadBool(profile, "email_verified") || ReadBool(profile, "verified_email");
                identity.AddClaim(new Claim(EmailVerifiedClaim, verified ? "true" : "false"));
                return Task.CompletedTask;
            };

            // The user pressed "Cancel" at Google, or the round trip failed: back to the login page.
            options.Events.OnRemoteFailure = ctx =>
            {
                ctx.Response.Redirect("/login?error=google_failed");
                ctx.HandleResponse();
                return Task.CompletedTask;
            };
        });

        return builder;
    }

    private static string? ReadString(JsonElement json, string name) =>
        json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool ReadBool(JsonElement json, string name) =>
        json.TryGetProperty(name, out var value) &&
        (value.ValueKind == JsonValueKind.True ||
         value.ValueKind == JsonValueKind.String && value.GetString() == "true");
}
