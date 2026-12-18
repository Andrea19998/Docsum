using Docsum.Application.Abstractions;

namespace Docsum.Application.UnitTests.Fakes;

public class FakePasswordHasher : IPasswordHasher
{
    /// <summary>How often Verify ran, to prove unknown emails still pay the hashing cost.</summary>
    public int VerifyCalls { get; private set; }

    public string Hash(string password) => "hashed:" + password;

    public bool Verify(string password, string? hash)
    {
        VerifyCalls++;
        return hash is not null && hash == "hashed:" + password;
    }
}
