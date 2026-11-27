using System.Diagnostics;
using System.Text;
using Docsum.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Docsum.Infrastructure.Processing;

/// <summary>
/// OCR with the locally installed Tesseract CLI: pdftoppm renders each page to a grayscale PNG,
/// Tesseract reads it. Scans never leave the machine.
/// </summary>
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

    public async Task<string> RecognizeAsync(Stream pdf, CancellationToken ct)
    {
        var workDir = Directory.CreateTempSubdirectory("docsum-ocr-");
        try
        {
            var input = Path.Combine(workDir.FullName, "input.pdf");
            await using (var file = File.Create(input))
                await pdf.CopyToAsync(file, ct);

            await RunAsync(_options.PdftoppmPath,
                ["-r", _options.Dpi.ToString(), "-gray", "-png", "-l", _options.MaxPages.ToString(),
                    input, Path.Combine(workDir.FullName, "page")],
                TimeSpan.FromSeconds(_options.PageTimeoutSeconds * 2), ct);

            // pdftoppm zero-pads page numbers (page-01.png ...), so ordinal order is page order.
            var pages = workDir.GetFiles("page-*.png")
                .OrderBy(f => f.Name, StringComparer.Ordinal)
                .ToList();
            if (pages.Count == 0)
                throw new InvalidOperationException("pdftoppm produced no page images.");

            var text = new StringBuilder();
            foreach (var page in pages)
            {
                var pageText = await RunAsync(_options.TesseractPath,
                    [page.FullName, "stdout", "-l", _options.Languages],
                    TimeSpan.FromSeconds(_options.PageTimeoutSeconds), ct);
                text.AppendLine(pageText.Trim()).AppendLine();
            }

            return text.ToString().Trim();
        }
        finally
        {
            try
            {
                workDir.Delete(recursive: true);
            }
            catch (IOException ex)
            {
                _logger.LogWarning(ex, "Could not delete OCR temp folder {Path}", workDir.FullName);
            }
        }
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
            // Throws when a binary is missing; also proves the language data is installed.
            RunAsync(_options.PdftoppmPath, ["-v"], TimeSpan.FromSeconds(10), CancellationToken.None)
                .GetAwaiter().GetResult();
            var languages = RunAsync(_options.TesseractPath, ["--list-langs"], TimeSpan.FromSeconds(10),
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

    /// <summary>Runs a tool without a shell (arguments are never parsed) and returns its stdout.</summary>
    private static async Task<string> RunAsync(
        string fileName, IEnumerable<string> arguments, TimeSpan timeout, CancellationToken ct)
    {
        var startInfo = new ProcessStartInfo(fileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments) startInfo.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new InvalidOperationException($"'{fileName}' could not be started ({ex.Message}).", ex);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);

        // Read both streams concurrently so a full stderr pipe cannot block the process.
        var stdout = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
        var stderr = process.StandardError.ReadToEndAsync(timeoutCts.Token);
        try
        {
            await process.WaitForExitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { /* already exited */ }
            if (ct.IsCancellationRequested) throw;
            throw new TimeoutException($"'{Path.GetFileName(fileName)}' did not finish within {timeout.TotalSeconds:0} seconds.");
        }

        var output = await stdout;
        var errors = await stderr;
        if (process.ExitCode != 0)
            throw new InvalidOperationException(
                $"'{Path.GetFileName(fileName)}' exited with code {process.ExitCode}: {errors.Trim()}");

        // Some tools (pdftoppm -v) print to stderr only.
        return output.Length > 0 ? output : errors;
    }
}
