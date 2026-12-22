using Docsum.Application.Abstractions;
using Docsum.Infrastructure.Processing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Docsum.Infrastructure.Ai;

public class VisionPageReader : IVisionReader
{
    private const string SystemPrompt =
        """
        You transcribe one page of a scanned German letter or form into plain text.
        Rules:
        - Copy the text exactly as printed, in reading order: letterhead, address blocks, body, footer.
        - Never correct, complete or normalise names, numbers, dates, amounts or reference codes. Copy them character by character.
        - Checkboxes: write [x] for a ticked box and [ ] for an empty one, followed by its label.
        - Handwriting: write (handwritten: ...). Signatures: write (signature).
        - Text you cannot read with certainty, or that is covered by a stamp, overprint or barcode: write [unreadable]. Never guess or reconstruct it.
        - Tables: use Markdown tables.
        - Skip logos, barcodes, QR codes, decorative lines and machine-readable code strips (long runs of digits or symbols printed along the page edges or bottom).
        - Output only the transcription: no introduction, no comments, no summary, no code fences.
        """;

    private const string OcrHintPrompt =
        """

        You also get text that a traditional OCR engine read from the same page. It is often right about individual letters (names, words) but garbles digits, symbols and layout, and includes junk from logos and stamps. Use it as a second opinion for the spelling of words and names. Never take digits, dates, amounts, IBANs or reference numbers from the OCR text: read every digit yourself from the image. Where the image and the OCR text disagree, trust the image.
        """;

    private const string PhotoPrompt =
        """

        This image is a photo or screenshot the user took, often of a form that is not filled in yet.
        - Write each empty field as its label followed by ____ and keep the numbering of the fields. Never fill in a field yourself.
        - If the image contains no text, describe in one or two sentences what it shows, starting with "(photo)".
        """;

    private readonly VisionOptions _options;
    private readonly OpenAiChatCompletion _client;
    private readonly ILogger<VisionPageReader> _logger;
    private readonly Lazy<bool> _rendererAvailable;

    public VisionPageReader(
        HttpClient http, IOptions<VisionOptions> vision, IOptions<AiOptions> ai, ILogger<VisionPageReader> logger)
    {
        _options = vision.Value;
        _logger = logger;

        var text = ai.Value;
        _client = new OpenAiChatCompletion(http, Options.Create(new AiOptions
        {
            BaseUrl = string.IsNullOrWhiteSpace(_options.BaseUrl) ? text.BaseUrl : _options.BaseUrl,
            ApiKey = string.IsNullOrWhiteSpace(_options.ApiKey) ? text.ApiKey : _options.ApiKey,
            Model = _options.Model,
            TimeoutSeconds = _options.TimeoutSeconds,
            SectionLabel = VisionOptions.SectionName
        }));

        _rendererAvailable = new Lazy<bool>(CheckRenderer);
    }

    public bool IsAvailable => _options.Enabled && _client.IsConfigured && _rendererAvailable.Value;

    public async Task<IReadOnlyList<string?>> ReadAsync(
        Stream pdf, IReadOnlyList<string> ocrPages, CancellationToken ct)
    {
        using var pages = await PdfPageRenderer.RenderAsync(pdf, _options.PdftoppmPath, _options.Dpi,
            _options.MaxPages, TimeSpan.FromSeconds(_options.TimeoutSeconds), ct);

        var call = CallOptions();
        var results = new List<string?>();
        for (var i = 0; i < pages.Files.Count; i++)
        {
            var hint = i < ocrPages.Count && !string.IsNullOrWhiteSpace(ocrPages[i]) ? ocrPages[i] : null;
            try
            {
                results.Add(await ReadPageAsync(pages.Files[i], hint, call, ct));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (results.All(r => r is null)) throw;

                _logger.LogWarning(ex, "Vision reading stopped at page {Page}; later pages use OCR text.", i + 1);
                break;
            }
        }

        return results;
    }

    public async Task<string?> ReadImageAsync(ChatImage image, string? ocrText, CancellationToken ct)
    {
        try
        {
            var reply = await TranscribeAsync(image, SystemPrompt + PhotoPrompt, ocrText, CallOptions(), ct);
            var text = TranscriptCleanup.Clean(reply.Content, out var removedRepetition);
            if (!reply.Truncated || removedRepetition) return text;

            _logger.LogInformation("Reading a chat photo hit the output limit.");
            return string.IsNullOrWhiteSpace(ocrText)
                ? text + "\n[the rest of the image was not read]"
                : ocrText;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Reading a chat photo with the vision model failed.");
            throw;
        }
    }

    private ChatCallOptions CallOptions() => new(
        Temperature: 0,
        MaxOutputTokens: _options.MaxOutputTokens,
        MaxAttempts: 3,
        MaxRetryDelay: TimeSpan.FromSeconds(_options.MaxRateLimitWaitSeconds),
        DefaultRetryDelay: TimeSpan.FromSeconds(60));

    private Task<ChatReply> TranscribeAsync(
        ChatImage image, string prompt, string? ocrHint, ChatCallOptions call, CancellationToken ct)
    {
        var hasHint = !string.IsNullOrWhiteSpace(ocrHint);
        var instruction = hasHint
            ? $"OCR text of this page (may contain errors):\n<ocr>\n{ocrHint}\n</ocr>\nTranscribe this page."
            : "Transcribe this page.";
        return _client.CompleteAsync(hasHint ? prompt + OcrHintPrompt : prompt,
            [new ChatTurn("user", instruction, [image])], call, ct);
    }

    private async Task<string?> ReadPageAsync(string imagePath, string? ocrHint, ChatCallOptions call, CancellationToken ct)
    {
        var image = new ChatImage(await File.ReadAllBytesAsync(imagePath, ct), "image/png");
        var reply = await TranscribeAsync(image, SystemPrompt, ocrHint, call, ct);

        var text = TranscriptCleanup.Clean(reply.Content, out var removedRepetition);

        if (reply.Truncated && !removedRepetition)
        {
            _logger.LogInformation("Vision transcription of {Page} hit the output limit; using OCR text.",
                Path.GetFileName(imagePath));
            return null;
        }

        return text;
    }

    private bool CheckRenderer()
    {
        try
        {
            ProcessRunner.RunAsync(_options.PdftoppmPath, ["-v"], TimeSpan.FromSeconds(10), CancellationToken.None)
                .GetAwaiter().GetResult();
            _logger.LogInformation("Vision reading available ({Model}).", _options.Model);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Vision reading unavailable: {Reason} Install poppler-utils.", ex.Message);
            return false;
        }
    }
}
