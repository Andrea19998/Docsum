using System.Security.Cryptography;
using Docsum.Application.Abstractions;
using Microsoft.AspNetCore.DataProtection;

namespace Docsum.Infrastructure.Security;

/// <summary>
/// Confirmation links signed and encrypted with ASP.NET Data Protection: they cannot be forged or
/// edited, expire on their own, and need no database table.
/// </summary>
public class DataProtectionEmailTokens(IDataProtectionProvider provider) : IEmailVerificationTokens
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    private readonly ITimeLimitedDataProtector _protector =
        provider.CreateProtector("Docsum.EmailVerification.v1").ToTimeLimitedDataProtector();

    public string Create(string payload) => _protector.Protect(payload, Lifetime);

    public string? Read(string token)
    {
        try
        {
            return _protector.Unprotect(token);
        }
        catch (CryptographicException)
        {
            return null; // forged, damaged or expired
        }
    }
}
