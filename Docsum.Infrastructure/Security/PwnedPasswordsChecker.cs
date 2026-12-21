using System.Security.Cryptography;
using System.Text;
using Docsum.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace Docsum.Infrastructure.Security;

public class PwnedPasswordsChecker(HttpClient http, ILogger<PwnedPasswordsChecker> logger) : IBreachedPasswordChecker
{
    public static readonly Uri BaseAddress = new("https://api.pwnedpasswords.com/");
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    private const int PrefixLength = 5;

    public async Task<bool> IsBreachedAsync(string password, CancellationToken ct)
    {
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(password)));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"range/{hash[..PrefixLength]}");
            request.Headers.Add("Add-Padding", "true");
            request.Headers.UserAgent.ParseAdd("password-check");

            using var response = await http.SendAsync(request, ct);
            response.EnsureSuccessStatusCode();
            return ContainsSuffix(await response.Content.ReadAsStringAsync(ct), hash[PrefixLength..]);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Breached-password check unavailable; the password was accepted unchecked");
            return false;
        }
    }

    private static bool ContainsSuffix(string body, string suffix)
    {
        foreach (var line in body.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split(':');
            if (parts.Length == 2 && parts[0].Equals(suffix, StringComparison.OrdinalIgnoreCase))
                return parts[1] != "0";
        }

        return false;
    }
}
