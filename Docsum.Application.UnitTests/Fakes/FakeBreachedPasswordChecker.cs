using Docsum.Application.Abstractions;

namespace Docsum.Application.UnitTests.Fakes;

public class FakeBreachedPasswordChecker : IBreachedPasswordChecker
{
    public HashSet<string> Breached { get; } = [];
    public int Calls { get; private set; }

    public Task<bool> IsBreachedAsync(string password, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult(Breached.Contains(password));
    }
}
