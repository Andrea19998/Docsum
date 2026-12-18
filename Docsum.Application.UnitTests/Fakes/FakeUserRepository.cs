using Docsum.Application.Abstractions;
using Docsum.Domain;

namespace Docsum.Application.UnitTests.Fakes;

public class FakeUserRepository : IUserRepository
{
    private int _nextId = 1;

    public List<User> Users { get; } = [];
    public List<ExternalLogin> ExternalLogins { get; } = [];

    public Task<User?> GetByIdAsync(int id, CancellationToken ct) =>
        Task.FromResult(Users.FirstOrDefault(u => u.Id == id));

    public Task<User?> GetByEmailAsync(string email, CancellationToken ct) =>
        Task.FromResult(Users.FirstOrDefault(u => u.Email == email));

    public Task<User?> GetByExternalLoginAsync(string provider, string providerKey, CancellationToken ct)
    {
        var login = ExternalLogins.FirstOrDefault(l => l.Provider == provider && l.ProviderKey == providerKey);
        return Task.FromResult(login is null ? null : Users.FirstOrDefault(u => u.Id == login.UserId));
    }

    public Task AddAsync(User user, CancellationToken ct)
    {
        user.Id = _nextId++;
        Users.Add(user);
        return Task.CompletedTask;
    }

    public Task AddExternalLoginAsync(ExternalLogin login, CancellationToken ct)
    {
        ExternalLogins.Add(login);
        return Task.CompletedTask;
    }

    public Task SaveAsync(User user, CancellationToken ct) => Task.CompletedTask;
}
