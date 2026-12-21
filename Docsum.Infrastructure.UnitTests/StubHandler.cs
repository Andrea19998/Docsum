using System.Net;
using System.Text;

namespace Docsum.Infrastructure.UnitTests;

/// <summary>Replays canned responses and counts how many times it was called.</summary>
internal sealed class StubHandler(params HttpResponseMessage[] responses) : HttpMessageHandler
{
    private readonly Queue<HttpResponseMessage> _responses = new(responses);

    public int Calls { get; private set; }
    public List<HttpRequestMessage> Requests { get; } = [];

    /// <summary>JSON bodies of the requests received, in order.</summary>
    public List<string> RequestBodies { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        Requests.Add(request);
        if (request.Content is not null)
            RequestBodies.Add(await request.Content.ReadAsStringAsync(cancellationToken));
        if (_responses.Count == 0)
            throw new InvalidOperationException("StubHandler received more calls than responses.");

        return _responses.Dequeue();
    }

    public static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage RateLimited(TimeSpan retryAfter)
    {
        var response = Json(HttpStatusCode.TooManyRequests,
            """{"error":{"message":"Rate limit reached for requests"}}""");
        response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(retryAfter);
        return response;
    }

    public const string SuccessBody =
        """{"choices":[{"message":{"role":"assistant","content":"Pay 260 EUR by 15.12.2026."}}]}""";
}
