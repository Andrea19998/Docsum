using System.Net;
using Docsum.Infrastructure.Security;
using Microsoft.Extensions.Logging.Abstractions;

namespace Docsum.Infrastructure.UnitTests.Security;

public class PwnedPasswordsCheckerTests
{
    private const string Password = "password";
    private const string Prefix = "5BAA6";
    private const string Suffix = "1E4C9B93F3F0682250B6CF8331B7EE68FD8";
    private const string OtherSuffix = "003D68EB55068C33ACE09247EE4C639306B";

    [Theory]
    [InlineData($"{OtherSuffix}:3\r\n{Suffix}:52373976\r\n", true)]
    [InlineData($"{OtherSuffix}:3\r\n", false)]
    [InlineData($"{Suffix}:0\r\n", false)]
    [InlineData("", false)]
    public async Task ReadsTheAnswer(string body, bool expected)
    {
        var handler = new StubHandler(Text(HttpStatusCode.OK, body));

        Assert.Equal(expected, await Checker(handler).IsBreachedAsync(Password, default));
    }

    [Fact]
    public async Task SendsOnlyTheFirstFiveHashCharacters_AndAsksForPadding()
    {
        var handler = new StubHandler(Text(HttpStatusCode.OK, ""));

        await Checker(handler).IsBreachedAsync(Password, default);

        var request = Assert.Single(handler.Requests);
        Assert.Equal($"https://api.pwnedpasswords.com/range/{Prefix}", request.RequestUri!.AbsoluteUri);
        Assert.Null(request.Content);
        Assert.Equal("true", Assert.Single(request.Headers.GetValues("Add-Padding")));
        Assert.DoesNotContain(Suffix, request.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ServiceError_AcceptsThePassword()
    {
        var handler = new StubHandler(Text(HttpStatusCode.ServiceUnavailable, ""));

        Assert.False(await Checker(handler).IsBreachedAsync(Password, default));
    }

    [Fact]
    public async Task Timeout_AcceptsThePassword()
    {
        var checker = Checker(new HangingHandler(), TimeSpan.FromMilliseconds(50));

        Assert.False(await checker.IsBreachedAsync(Password, default));
    }

    [Fact]
    public async Task CancelledRequest_Propagates()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Checker(new HangingHandler()).IsBreachedAsync(Password, cts.Token));
    }

    private static PwnedPasswordsChecker Checker(HttpMessageHandler handler, TimeSpan? timeout = null) =>
        new(new HttpClient(handler)
        {
            BaseAddress = PwnedPasswordsChecker.BaseAddress,
            Timeout = timeout ?? PwnedPasswordsChecker.Timeout
        }, NullLogger<PwnedPasswordsChecker>.Instance);

    private static HttpResponseMessage Text(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body) };

    private sealed class HangingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            await Task.Delay(System.Threading.Timeout.Infinite, ct);
            throw new InvalidOperationException();
        }
    }
}
