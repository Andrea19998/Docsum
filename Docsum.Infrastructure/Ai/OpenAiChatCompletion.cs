using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Docsum.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace Docsum.Infrastructure.Ai;

public record ChatCallOptions(
    double Temperature = 0.2,
    int? MaxOutputTokens = null,
    int MaxAttempts = 3,
    TimeSpan? MaxRetryDelay = null,
    TimeSpan? DefaultRetryDelay = null);

public record ChatReply(string Content, bool Truncated);

public class OpenAiChatCompletion(HttpClient http, IOptions<AiOptions> options) : IChatCompletion
{
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan DefaultRetryDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RetryMargin = TimeSpan.FromSeconds(1);

    private static readonly JsonSerializerOptions JsonOptions =
        new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private AiOptions Options => options.Value;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Options.BaseUrl) &&
        !string.IsNullOrWhiteSpace(Options.Model) &&
        !string.IsNullOrWhiteSpace(Options.ApiKey);

    public async Task<string> CompleteAsync(
        string systemPrompt, IReadOnlyList<ChatTurn> messages, CancellationToken ct) =>
        (await CompleteAsync(systemPrompt, messages, new ChatCallOptions(), ct)).Content;

    public async Task<ChatReply> CompleteAsync(
        string systemPrompt, IReadOnlyList<ChatTurn> messages, ChatCallOptions call, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            HttpResponseMessage response;
            try
            {
                using var request = BuildRequest(systemPrompt, messages, call);
                response = await http.SendAsync(request, ct);
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new InvalidOperationException(
                    $"The AI provider did not respond within {Options.TimeoutSeconds} seconds.");
            }

            using (response)
            {
                var body = await response.Content.ReadAsStringAsync(ct);

                if (response.IsSuccessStatusCode) return ParseReply(body);

                if (response.StatusCode == HttpStatusCode.TooManyRequests && attempt < call.MaxAttempts)
                {
                    var delay = RetryDelay(response, call.DefaultRetryDelay ?? DefaultRetryDelay);
                    if (delay <= (call.MaxRetryDelay ?? MaxRetryDelay))
                    {
                        await Task.Delay(delay > TimeSpan.Zero ? delay + RetryMargin : delay, ct);
                        continue;
                    }
                }

                throw new InvalidOperationException(response.StatusCode == HttpStatusCode.TooManyRequests
                    ? DescribeRateLimit(response)
                    : Describe(response.StatusCode, body));
            }
        }
    }

    private HttpRequestMessage BuildRequest(
        string systemPrompt, IReadOnlyList<ChatTurn> messages, ChatCallOptions call)
    {
        var payload = new
        {
            model = Options.Model,
            temperature = call.Temperature,
            max_completion_tokens = call.MaxOutputTokens,
            messages = new object[] { new { role = "system", content = systemPrompt } }
                .Concat(messages.Select(ToMessage))
                .ToArray()
        };

        var request = new HttpRequestMessage(
            HttpMethod.Post, $"{Options.BaseUrl.TrimEnd('/')}/chat/completions");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Options.ApiKey);
        request.Content = JsonContent.Create(payload, options: JsonOptions);
        return request;
    }

    private static object ToMessage(ChatTurn turn) =>
        turn.Images is not { Count: > 0 } images
            ? new { role = turn.Role, content = turn.Content }
            : new
            {
                role = turn.Role,
                content = images
                    .Select(image => (object)new
                    {
                        type = "image_url",
                        image_url = new { url = $"data:{image.MediaType};base64,{Convert.ToBase64String(image.Data)}" }
                    })
                    .Append(new { type = "text", text = turn.Content })
                    .ToArray()
            };

    private static ChatReply ParseReply(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            var choice = json.RootElement.GetProperty("choices")[0];
            var content = choice.GetProperty("message").GetProperty("content").GetString();
            var truncated = choice.TryGetProperty("finish_reason", out var reason) &&
                            reason.ValueKind == JsonValueKind.String && reason.GetString() == "length";

            return new ChatReply(content ?? string.Empty, truncated);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException
                                       or InvalidOperationException or IndexOutOfRangeException)
        {
            throw new InvalidOperationException(
                "The AI provider returned a response Docsum could not read.", ex);
        }
    }

    private static TimeSpan RetryDelay(HttpResponseMessage response, TimeSpan fallback)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter?.Delta is { } delta) return delta;
        if (retryAfter?.Date is { } date)
        {
            var wait = date - DateTimeOffset.UtcNow;
            return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
        }

        return fallback;
    }

    private static string DescribeRateLimit(HttpResponseMessage response)
    {
        var wait = RetryDelay(response, TimeSpan.Zero);
        var when = wait.TotalSeconds switch
        {
            < 1 => "shortly",
            < 90 => $"in about {Math.Ceiling(wait.TotalSeconds)} seconds",
            _ => $"in about {Math.Ceiling(wait.TotalMinutes)} minutes"
        };
        return $"The AI provider's request limit is used up for now (429). Try again {when}.";
    }

    private string Describe(HttpStatusCode status, string body)
    {
        var detail = ProviderMessage(body);
        var suffix = string.IsNullOrWhiteSpace(detail) ? string.Empty : $" Provider said: {detail}";

        return status switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                $"The AI provider rejected the credentials ({(int)status}). " +
                $"Check {Options.SectionLabel}:ApiKey.{suffix}",
            HttpStatusCode.NotFound =>
                $"The AI model '{Options.Model}' is not available (404). Check {Options.SectionLabel}:Model — " +
                $"GET {Options.BaseUrl.TrimEnd('/')}/models lists the models your key can use.{suffix}",
            HttpStatusCode.BadRequest =>
                $"The AI provider rejected the request (400).{suffix}",
            _ => $"The AI provider returned {(int)status}.{suffix}"
        };
    }

    private static string ProviderMessage(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            if (json.RootElement.TryGetProperty("error", out var error) &&
                error.TryGetProperty("message", out var message) &&
                message.GetString() is { Length: > 0 } text)
                return Truncate(text, 300);
        }
        catch (JsonException)
        {
            // not JSON; fall back to the raw body
        }

        return Truncate(body, 300);
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max] + "...";
}
