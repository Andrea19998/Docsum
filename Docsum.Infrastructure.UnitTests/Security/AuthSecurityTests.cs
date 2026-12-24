using Docsum.Application.Abstractions;
using Docsum.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;

namespace Docsum.Infrastructure.UnitTests.Security;

public class DataProtectionEmailTokensTests
{
    private readonly DataProtectionEmailTokens _tokens = new(new EphemeralDataProtectionProvider());

    [Theory]
    [InlineData(EmailTokenPurpose.ConfirmEmail)]
    [InlineData(EmailTokenPurpose.ResetPassword)]
    public void RoundTrips(EmailTokenPurpose purpose)
    {
        Assert.Equal("42:abc", _tokens.Read(purpose, _tokens.Create(purpose, "42:abc")));
    }

    [Theory]
    [InlineData(EmailTokenPurpose.ConfirmEmail, EmailTokenPurpose.ResetPassword)]
    [InlineData(EmailTokenPurpose.ResetPassword, EmailTokenPurpose.ConfirmEmail)]
    public void TokenForAnotherPurpose_ReadsAsNull(EmailTokenPurpose created, EmailTokenPurpose read)
    {
        Assert.Null(_tokens.Read(read, _tokens.Create(created, "42:abc")));
    }

    [Fact]
    public void ResetLinks_ExpireSoonerThanConfirmationLinks()
    {
        Assert.Equal(TimeSpan.FromHours(1), DataProtectionEmailTokens.LifetimeOf(EmailTokenPurpose.ResetPassword));
        Assert.Equal(TimeSpan.FromHours(24), DataProtectionEmailTokens.LifetimeOf(EmailTokenPurpose.ConfirmEmail));
    }

    [Fact]
    public void TamperedToken_ReadsAsNull()
    {
        var token = _tokens.Create(EmailTokenPurpose.ConfirmEmail, "42:abc");
        var tampered = token[..^4] + (token[^4] == 'A' ? 'B' : 'A') + token[^3..];

        Assert.Null(_tokens.Read(EmailTokenPurpose.ConfirmEmail, tampered));
        Assert.Null(_tokens.Read(EmailTokenPurpose.ConfirmEmail, "not a token"));
    }

    [Fact]
    public void TokenFromAnotherKeyRing_ReadsAsNull()
    {
        var foreign = new DataProtectionEmailTokens(new EphemeralDataProtectionProvider()).Create(EmailTokenPurpose.ConfirmEmail, "42:abc");

        Assert.Null(_tokens.Read(EmailTokenPurpose.ConfirmEmail, foreign));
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
