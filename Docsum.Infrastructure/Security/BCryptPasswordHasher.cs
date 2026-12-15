using Docsum.Application.Abstractions;

namespace Docsum.Infrastructure.Security;

public class BCryptPasswordHasher : IPasswordHasher
{
    // Same cost factor as real hashes, so checking against it takes as long as a real login.
    private static readonly Lazy<string> DummyHash = new(() => BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString()));

    public string Hash(string password) => BCrypt.Net.BCrypt.HashPassword(password);

    public bool Verify(string password, string? hash)
    {
        if (hash is null)
        {
            BCrypt.Net.BCrypt.Verify(password, DummyHash.Value);
            return false;
        }

        return BCrypt.Net.BCrypt.Verify(password, hash);
    }
}
