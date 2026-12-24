using Docsum.Application.Abstractions;

namespace Docsum.Application.UnitTests.Fakes;

public class FakeEmailTokens : IEmailTokens
{
    public string Create(EmailTokenPurpose purpose, string payload) => Prefix(purpose) + payload;

    public string? Read(EmailTokenPurpose purpose, string token) =>
        token.StartsWith(Prefix(purpose)) ? token[Prefix(purpose).Length..] : null;

    private static string Prefix(EmailTokenPurpose purpose) => $"{purpose}.";
}
