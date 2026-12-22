using System.Net;
using System.Text.Json;
using Docsum.Application.Abstractions;
using Docsum.Domain;
using Docsum.Infrastructure.Ai;
using Microsoft.Extensions.Options;

namespace Docsum.Infrastructure.UnitTests.Ai;

public class ChatClientVisionTests
{
    private static OpenAiChatCompletion Create(HttpMessageHandler handler) =>
        new(new HttpClient(handler), Options.Create(new AiOptions
        {
            BaseUrl = "https://example.test/v1", Model = "vision-model", ApiKey = "key", SectionLabel = "Vision"
        }));

    private static readonly ChatImage Page = new([0x89, 0x50, 0x4E, 0x47], "image/png");

    [Fact]
    public async Task ImageTurn_IsSentAsImageThenTextParts()
    {
        var stub = new StubHandler(StubHandler.Json(HttpStatusCode.OK, StubHandler.SuccessBody));

        await Create(stub).CompleteAsync("system", [new ChatTurn("user", "Transcribe this page.", [Page])],
            new ChatCallOptions(Temperature: 0, MaxOutputTokens: 1000), CancellationToken.None);

        using var json = JsonDocument.Parse(Assert.Single(stub.RequestBodies));
        var root = json.RootElement;
        Assert.Equal(1000, root.GetProperty("max_completion_tokens").GetInt32());
        Assert.Equal(0, root.GetProperty("temperature").GetDouble());

        var parts = root.GetProperty("messages")[1].GetProperty("content");
        Assert.Equal("image_url", parts[0].GetProperty("type").GetString());
        Assert.Equal("data:image/png;base64,iVBORw==", parts[0].GetProperty("image_url").GetProperty("url").GetString());
        Assert.Equal("text", parts[1].GetProperty("type").GetString());
        Assert.Equal("Transcribe this page.", parts[1].GetProperty("text").GetString());
    }

    [Fact]
    public async Task TextTurn_StaysPlainString_AndOmitsOutputLimit()
    {
        var stub = new StubHandler(StubHandler.Json(HttpStatusCode.OK, StubHandler.SuccessBody));

        await Create(stub).CompleteAsync("system", [new ChatTurn("user", "Hi")], CancellationToken.None);

        using var json = JsonDocument.Parse(Assert.Single(stub.RequestBodies));
        Assert.False(json.RootElement.TryGetProperty("max_completion_tokens", out _));
        Assert.Equal(JsonValueKind.String, json.RootElement.GetProperty("messages")[1].GetProperty("content").ValueKind);
    }

    [Theory]
    [InlineData("length", true)]
    [InlineData("stop", false)]
    public async Task FinishReason_SetsTruncated(string finishReason, bool truncated)
    {
        var body = $$"""{"choices":[{"message":{"content":"Seite 1"},"finish_reason":"{{finishReason}}"}]}""";
        var stub = new StubHandler(StubHandler.Json(HttpStatusCode.OK, body));

        var reply = await Create(stub).CompleteAsync("s", [new ChatTurn("user", "x")], new ChatCallOptions(), CancellationToken.None);

        Assert.Equal(truncated, reply.Truncated);
        Assert.Equal("Seite 1", reply.Content);
    }

    [Fact]
    public async Task BackgroundCall_WaitsOutLongerRateLimits()
    {
        var stub = new StubHandler(
            StubHandler.RateLimited(TimeSpan.FromSeconds(1)),
            StubHandler.RateLimited(TimeSpan.FromSeconds(1)),
            StubHandler.Json(HttpStatusCode.OK, StubHandler.SuccessBody));

        var reply = await Create(stub).CompleteAsync("s", [new ChatTurn("user", "x")],
            new ChatCallOptions(MaxAttempts: 3, MaxRetryDelay: TimeSpan.FromSeconds(2)), CancellationToken.None);

        Assert.Equal(3, stub.Calls);
        Assert.False(reply.Truncated);
    }

    [Fact]
    public async Task Errors_NameTheVisionSection()
    {
        var stub = new StubHandler(StubHandler.Json(HttpStatusCode.Unauthorized, """{"error":{"message":"bad key"}}"""));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Create(stub).CompleteAsync("s", [new ChatTurn("user", "x")], CancellationToken.None));

        Assert.Contains("Vision:ApiKey", ex.Message);
    }
}

public class TranscriptCleanupTests
{
    [Fact]
    public void RunawayDigits_AreCutAndMarked()
    {
        var text = "Internet: www.jobcenterkoeln.de\n134536 9070/049949/25 11 2026/-/-\n0351000003700000000000000000000000000000";

        var cleaned = TranscriptCleanup.Clean(text, out var removed);

        Assert.True(removed);
        Assert.EndsWith("2026/-/-\n03510000037 [unreadable]", cleaned);
    }

    [Theory]
    [InlineData("IBAN DE50 7600 0000 0076 0016 17")]
    [InlineData("Datum ______________________ Unterschrift")]
    [InlineData("[ ] ja [ ] nein ..............")]
    public void NormalText_IsUntouched(string text)
    {
        Assert.Equal(text, TranscriptCleanup.Clean(text, out var removed));
        Assert.False(removed);
    }

    [Fact]
    public void CodeFences_AreRemoved()
    {
        Assert.Equal("Guten Tag", TranscriptCleanup.Clean("```text\nGuten Tag\n```", out _));
    }
}

public class AiDocumentSummarizerTests
{
    private sealed class CapturingChat : IChatCompletion
    {
        public string? SystemPrompt { get; private set; }
        public bool IsConfigured => true;

        public Task<string> CompleteAsync(string systemPrompt, IReadOnlyList<ChatTurn> messages, CancellationToken ct)
        {
            SystemPrompt = systemPrompt;
            return Task.FromResult("- summary");
        }
    }

    [Theory]
    [InlineData(TextSource.PdfText, false)]
    [InlineData(TextSource.Ocr, true)]
    [InlineData(TextSource.Vision, true)]
    public async Task ScanSources_GetRecognitionErrorGuidance(TextSource source, bool expectWarning)
    {
        var chat = new CapturingChat();

        await new AiDocumentSummarizer(chat).SummarizeAsync("Bescheid", source, CancellationToken.None);

        Assert.Equal(expectWarning, chat.SystemPrompt!.Contains("recognised from a scanned image"));
        Assert.Equal(expectWarning, chat.SystemPrompt.Contains("never mention OCR"));
    }
}

public class VisionPhotoTests
{
    private const string Body =
        """{"choices":[{"finish_reason":"FINISH","message":{"role":"assistant","content":"1. Aktenzeichen ____"}}]}""";

    [Theory]
    [InlineData("stop", "1. Aktenzeicben", "1. Aktenzeichen ____")]
    [InlineData("length", "1. Aktenzeicben\n40. Unterschrift", "1. Aktenzeicben\n40. Unterschrift")]
    [InlineData("length", null, "1. Aktenzeichen ____\n[the rest of the image was not read]")]
    public async Task ReadImage_UsesTheOcrText_WhenTheAnswerIsCutOff(string finish, string? ocrText, string expected)
    {
        var handler = new StubHandler(StubHandler.Json(HttpStatusCode.OK, Body.Replace("FINISH", finish)));
        var reader = new VisionPageReader(new HttpClient(handler),
            Options.Create(new VisionOptions { Model = "vision-model" }),
            Options.Create(new AiOptions { BaseUrl = "https://ai.test/v1", Model = "text-model", ApiKey = "key" }),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<VisionPageReader>.Instance);

        var text = await reader.ReadImageAsync(new ChatImage([1, 2, 3], "image/jpeg"), ocrText, default);

        Assert.Equal(expected, text);
        var request = Assert.Single(handler.RequestBodies);
        Assert.Contains("data:image/jpeg;base64,AQID", request);
        Assert.Equal(ocrText is not null, request.Contains("1. Aktenzeicben"));
        Assert.Contains("vision-model", request);
        Assert.Contains("Never fill in a field yourself", request);
    }
}
