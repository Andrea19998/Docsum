using Docsum.Application.Abstractions;

namespace Docsum.Application.UnitTests.Fakes;

public class FakePasswordHasher : IPasswordHasher
{
    public int VerifyCalls { get; private set; }

    public string Hash(string password) => "hashed:" + password;

    public bool Verify(string password, string? hash)
    {
        VerifyCalls++;
        return hash is not null && hash == "hashed:" + password;
    }
}
