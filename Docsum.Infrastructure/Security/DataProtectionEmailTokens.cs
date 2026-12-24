using System.Security.Cryptography;
using Docsum.Application.Abstractions;
using Microsoft.AspNetCore.DataProtection;

namespace Docsum.Infrastructure.Security;

public class DataProtectionEmailTokens(IDataProtectionProvider provider) : IEmailTokens
{
    private readonly ITimeLimitedDataProtector _confirmEmail =
        provider.CreateProtector("Docsum.EmailVerification.v1").ToTimeLimitedDataProtector();

    private readonly ITimeLimitedDataProtector _resetPassword =
        provider.CreateProtector("Docsum.PasswordReset.v1").ToTimeLimitedDataProtector();

    public static TimeSpan LifetimeOf(EmailTokenPurpose purpose) => purpose switch
    {
        EmailTokenPurpose.ConfirmEmail => TimeSpan.FromHours(24),
        EmailTokenPurpose.ResetPassword => TimeSpan.FromHours(1),
        _ => throw new ArgumentOutOfRangeException(nameof(purpose))
    };

    public string Create(EmailTokenPurpose purpose, string payload) =>
        ProtectorFor(purpose).Protect(payload, LifetimeOf(purpose));

    public string? Read(EmailTokenPurpose purpose, string token)
    {
        try
        {
            return ProtectorFor(purpose).Unprotect(token);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    private ITimeLimitedDataProtector ProtectorFor(EmailTokenPurpose purpose) => purpose switch
    {
        EmailTokenPurpose.ConfirmEmail => _confirmEmail,
        EmailTokenPurpose.ResetPassword => _resetPassword,
        _ => throw new ArgumentOutOfRangeException(nameof(purpose))
    };
}
