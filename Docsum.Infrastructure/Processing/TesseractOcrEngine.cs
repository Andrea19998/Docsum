using Docsum.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Docsum.Infrastructure.Processing;

public class TesseractOcrEngine : IOcrEngine
{
    private readonly OcrOptions _options;
    private readonly ILogger<TesseractOcrEngine> _logger;
    private readonly Lazy<bool> _available;

    public TesseractOcrEngine(IOptions<OcrOptions> options, ILogger<TesseractOcrEngine> logger)
    {
        _options = options.Value;
        _logger = logger;
        _available = new Lazy<bool>(CheckAvailability);
    }

    public bool IsAvailable => _available.Value;

    public async Task<IReadOnlyList<string>> RecognizeAsync(Stream pdf, CancellationToken ct)
    {
        using var pages = await PdfPageRenderer.RenderAsync(pdf, _options.PdftoppmPath, _options.Dpi,
            _options.MaxPages, TimeSpan.FromSeconds(_options.PageTimeoutSeconds * 2), ct);

        var texts = new List<string>();
        foreach (var page in pages.Files)
        {
            texts.Add(await RecognizeFileAsync(page, ct));
        }

        return texts;
    }

    public async Task<string> RecognizeImageAsync(ChatImage image, CancellationToken ct)
    {
        var path = Path.Combine(Path.GetTempPath(), $"docsum-{Guid.NewGuid():N}");
        try
        {
            await File.WriteAllBytesAsync(path, image.Data, ct);
            return await RecognizeFileAsync(path, ct);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private async Task<string> RecognizeFileAsync(string path, CancellationToken ct)
    {
        var text = await ProcessRunner.RunAsync(_options.TesseractPath,
            [path, "stdout", "-l", _options.Languages],
            TimeSpan.FromSeconds(_options.PageTimeoutSeconds), ct);
        return text.Trim();
    }

    private bool CheckAvailability()
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("OCR is disabled (Ocr:Enabled = false); scanned PDFs will fail.");
            return false;
        }

        try
        {
            ProcessRunner.RunAsync(_options.PdftoppmPath, ["-v"], TimeSpan.FromSeconds(10), CancellationToken.None)
                .GetAwaiter().GetResult();
            var languages = ProcessRunner.RunAsync(_options.TesseractPath, ["--list-langs"], TimeSpan.FromSeconds(10),
                    CancellationToken.None)
                .GetAwaiter().GetResult()
                .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .ToHashSet();

            var missing = _options.Languages.Split('+').Where(l => !languages.Contains(l)).ToList();
            if (missing.Count > 0)
            {
                _logger.LogWarning(
                    "OCR unavailable: Tesseract language data missing for {Languages}. " +
                    "Install e.g. tesseract-langpack-deu (Fedora) or tesseract-ocr-deu (Debian/Ubuntu).",
                    string.Join(", ", missing));
                return false;
            }

            _logger.LogInformation("OCR available (Tesseract, languages {Languages}).", _options.Languages);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                "OCR unavailable: {Reason} Install tesseract, its German language pack and poppler-utils " +
                "to read scanned PDFs.", ex.Message);
            return false;
        }
    }
}
