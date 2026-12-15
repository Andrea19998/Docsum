using Docsum.Application.Abstractions;
using Docsum.Domain;
using Microsoft.EntityFrameworkCore;

namespace Docsum.Infrastructure.Persistence;

public class UserRepository(AppDbContext db) : IUserRepository
{
    public Task<User?> GetByIdAsync(int id, CancellationToken ct) =>
        db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);

    public Task<User?> GetByEmailAsync(string email, CancellationToken ct) =>
        db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);

    public Task<User?> GetByExternalLoginAsync(string provider, string providerKey, CancellationToken ct) =>
        db.ExternalLogins
            .Where(l => l.Provider == provider && l.ProviderKey == providerKey)
            .Select(l => l.User)
            .FirstOrDefaultAsync(ct);

    public async Task AddAsync(User user, CancellationToken ct)
    {
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
    }

    public async Task AddExternalLoginAsync(ExternalLogin login, CancellationToken ct)
    {
        db.ExternalLogins.Add(login);
        await db.SaveChangesAsync(ct);
    }

    public Task SaveAsync(User user, CancellationToken ct) => db.SaveChangesAsync(ct);
}
