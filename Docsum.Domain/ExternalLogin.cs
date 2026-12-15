namespace Docsum.Domain;

/// <summary>
/// Links a user to an external identity. ProviderKey is the provider's stable subject id ("sub"),
/// never the email: emails can change at the provider, ids cannot.
/// </summary>
public class ExternalLogin
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public string Provider { get; set; } = string.Empty;
    public string ProviderKey { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
