using System.Security.Claims;
using Docsum.Application.Auth;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Docsum.Server.Auth;

public static class SessionValidation
{
    public const string StampClaim = "session_stamp";

    public static async Task ValidateAsync(CookieValidatePrincipalContext ctx)
    {
        var auth = ctx.HttpContext.RequestServices.GetRequiredService<AuthService>();
        var stamp = ctx.Principal?.FindFirstValue(StampClaim);

        if (!int.TryParse(ctx.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            || !await auth.IsSessionValidAsync(userId, stamp, ctx.HttpContext.RequestAborted))
            ctx.RejectPrincipal();
    }
}
