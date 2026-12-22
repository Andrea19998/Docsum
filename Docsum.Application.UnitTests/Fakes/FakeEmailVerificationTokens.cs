using Docsum.Application.Abstractions;

namespace Docsum.Application.UnitTests.Fakes;

public class FakeEmailVerificationTokens : IEmailVerificationTokens
{
    private const string Prefix = "tok.";

    public string Create(string payload) => Prefix + payload;

    public string? Read(string token) => token.StartsWith(Prefix) ? token[Prefix.Length..] : null;
}
