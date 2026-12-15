namespace Docsum.Application.Abstractions;

public interface IPasswordHasher
{
    string Hash(string password);

    /// <summary>
    /// With a null hash (unknown user, or a Google-only account) this still does the full hashing
    /// work and returns false, so response times do not reveal whether an account exists.
    /// </summary>
    bool Verify(string password, string? hash);
}
