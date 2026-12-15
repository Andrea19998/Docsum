namespace Docsum.Domain;

public class User
{
    public int Id { get; set; }
    public string Email { get; set; } = string.Empty;

    /// <summary>Null for accounts that only sign in with an external provider (Google).</summary>
    public string? PasswordHash { get; set; }

    /// <summary>
    /// Password accounts must confirm their email before logging in. Google accounts arrive
    /// confirmed, because Google has already verified the address.
    /// </summary>
    public bool EmailConfirmed { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
