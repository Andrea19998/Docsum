using Docsum.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;

namespace Docsum.Infrastructure.UnitTests.Security;

public class DataProtectionEmailTokensTests
{
    private readonly DataProtectionEmailTokens _tokens = new(new EphemeralDataProtectionProvider());

    [Fact]
    public void RoundTrips()
    {
        Assert.Equal("42:abc", _tokens.Read(_tokens.Create("42:abc")));
    }

    [Fact]
    public void TamperedToken_ReadsAsNull()
    {
        var token = _tokens.Create("42:abc");
        var tampered = token[..^4] + (token[^4] == 'A' ? 'B' : 'A') + token[^3..];

        Assert.Null(_tokens.Read(tampered));
        Assert.Null(_tokens.Read("not a token"));
    }

    [Fact]
    public void TokenFromAnotherKeyRing_ReadsAsNull()
    {
        var foreign = new DataProtectionEmailTokens(new EphemeralDataProtectionProvider()).Create("42:abc");

        Assert.Null(_tokens.Read(foreign));
    }
}

public class BCryptPasswordHasherTests
{
    private readonly BCryptPasswordHasher _hasher = new();

    [Fact]
    public void VerifiesOwnHash()
    {
        var hash = _hasher.Hash("correct horse battery");

        Assert.True(_hasher.Verify("correct horse battery", hash));
        Assert.False(_hasher.Verify("wrong", hash));
    }

    [Fact]
    public void NullHash_IsFalse()
    {
        Assert.False(_hasher.Verify("anything", null));
    }
}
