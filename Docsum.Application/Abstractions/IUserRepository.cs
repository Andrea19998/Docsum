using Docsum.Domain;

namespace Docsum.Application.Abstractions;

public interface IUserRepository
{
    Task<User?> GetByIdAsync(int id, CancellationToken ct);
    Task<User?> GetByEmailAsync(string email, CancellationToken ct);
    Task<User?> GetByExternalLoginAsync(string provider, string providerKey, CancellationToken ct);
    Task AddAsync(User user, CancellationToken ct);
    Task AddExternalLoginAsync(ExternalLogin login, CancellationToken ct);
    Task SaveAsync(User user, CancellationToken ct);
}
