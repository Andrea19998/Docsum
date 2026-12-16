using Docsum.Application.Abstractions;
using Docsum.Domain;

namespace Docsum.Application.Documents;

/// <summary>What happened while processing, so the caller can log failures.</summary>
/// <param name="VisionError">The vision model failed and OCR text was used instead (not fatal).</param>
public record ProcessingReport(
    DocumentStatus Status,
    Exception? Error = null,
    Exception? SummaryError = null,
    Exception? VisionError = null);

/// <summary>Outcome of a background vision upgrade.</summary>
/// <param name="Upgraded">The text was replaced with the vision model's reading.</param>
public record VisionUpgradeReport(bool Upgraded, Exception? VisionError = null, Exception? SummaryError = null);

/// <summary>
/// Turns an uploaded PDF into text and an optional summary. Mutates the document; the caller
/// persists it.
/// <para>
/// Scans are read in two steps. <see cref="ProcessAsync"/> uses local OCR, which takes seconds,
/// so the document is usable right away, and marks it <see cref="Document.VisionPending"/>.
/// <see cref="UpgradeWithVisionAsync"/> later lets the AI vision model re-read the pages (with the
/// OCR text as a hint), which can take minutes on rate-limited plans. Pages the vision model
/// cannot read keep their OCR text.
/// </para>
/// </summary>
public class DocumentProcessor(
    IFileStorage storage,
    IDocumentTextExtractor extractor,
    IOcrEngine ocr,
    IVisionReader vision,
    IDocumentSummarizer summarizer)
{
    /// <summary>
    /// Below this many visible characters per page the PDF is treated as a scan. Scans often carry
    /// a tiny text layer (page numbers, a stamp) that is not worth summarising.
    /// </summary>
    public const int MinCharsPerPage = 25;

    public const string MissingFileMessage = "The stored PDF file is missing. Please upload it again.";
    public const string UnreadableMessage = "Could not read this PDF. It may be encrypted or corrupted.";
    public const string OcrUnavailableMessage =
        "This PDF is a scanned image without a text layer, and text recognition (OCR) " +
        "is not installed on the server.";
    public const string OcrFailedMessage = "Text recognition failed for this scan. Please try again.";
    public const string NoTextFoundMessage =
        "No readable text was found, even with text recognition. " +
        "The scan may be blank, blurry or upside down.";

    public async Task<ProcessingReport> ProcessAsync(Document document, CancellationToken ct)
    {
        document.VisionPending = false;

        var pdf = await ReadAsync(document.StoredFileName, ct);
        if (pdf is null) return Fail(document, MissingFileMessage);

        PdfText extracted;
        try
        {
            extracted = await extractor.ExtractAsync(Open(pdf), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Fail(document, UnreadableMessage, ex);
        }

        var text = extracted.Text.Trim();
        var source = TextSource.PdfText;
        Exception? visionError = null;

        if (LooksScanned(extracted))
        {
            var scan = await ReadScanAsync(pdf, ct);
            if (scan.FailureMessage is not null)
                return Fail(document, scan.FailureMessage, scan.Error, scan.VisionError);

            text = scan.Text;
            source = scan.Source;
            visionError = scan.VisionError;
            document.VisionPending = scan.VisionPending;
        }

        document.ExtractedText = text;
        document.TextSource = source;

        Exception? summaryError = null;
        try
        {
            document.Summary = await summarizer.SummarizeAsync(text, source, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The text is usable without a summary (quota, network); the user can regenerate later.
            summaryError = ex;
        }

        document.Status = DocumentStatus.Done;
        document.ErrorMessage = null;
        return new ProcessingReport(DocumentStatus.Done, SummaryError: summaryError, VisionError: visionError);
    }

    /// <summary>
    /// Replaces a scan's OCR text (and summary) with the vision model's reading. Always clears
    /// <see cref="Document.VisionPending"/>, so a failure is not retried forever; the OCR text and
    /// its summary stay in place when anything goes wrong.
    /// </summary>
    public async Task<VisionUpgradeReport> UpgradeWithVisionAsync(Document document, CancellationToken ct)
    {
        document.VisionPending = false;
        if (!vision.IsAvailable) return new VisionUpgradeReport(false);

        var pdf = await ReadAsync(document.StoredFileName, ct);
        if (pdf is null) return new VisionUpgradeReport(false);

        string merged;
        try
        {
            // OCR again for per-page hints: the stored text is one string without page boundaries.
            var ocrPages = await TryOcrAsync(pdf, ct);
            var visionPages = await vision.ReadAsync(Open(pdf), ocrPages.Pages, ct);
            (merged, var usedVision) = Merge(visionPages, ocrPages.Pages);
            if (!usedVision || VisibleChars(merged) == 0) return new VisionUpgradeReport(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new VisionUpgradeReport(false, VisionError: ex);
        }

        document.ExtractedText = merged;
        document.TextSource = TextSource.Vision;

        Exception? summaryError = null;
        try
        {
            // Keep the OCR-based summary if the new one cannot be made.
            var summary = await summarizer.SummarizeAsync(merged, TextSource.Vision, ct);
            if (summary is not null) document.Summary = summary;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            summaryError = ex;
        }

        return new VisionUpgradeReport(true, SummaryError: summaryError);
    }

    public static bool LooksScanned(PdfText pdf) =>
        VisibleChars(pdf.Text) < MinCharsPerPage * Math.Max(1, pdf.PageCount);

    private record ScanResult(
        string Text,
        TextSource Source,
        bool VisionPending = false,
        string? FailureMessage = null,
        Exception? Error = null,
        Exception? VisionError = null);

    /// <summary>
    /// OCR first. If it finds text, that is the answer for now and vision runs later in the
    /// background. Only when OCR is missing, fails or finds nothing does the vision model read the
    /// scan straight away, since there is nothing else to show.
    /// </summary>
    private async Task<ScanResult> ReadScanAsync(byte[] pdf, CancellationToken ct)
    {
        if (!ocr.IsAvailable && !vision.IsAvailable)
            return new ScanResult("", TextSource.Ocr, FailureMessage: OcrUnavailableMessage);

        var (ocrPages, ocrError) = await TryOcrAsync(pdf, ct);
        var ocrText = JoinPages(ocrPages);
        if (VisibleChars(ocrText) > 0)
            return new ScanResult(ocrText, TextSource.Ocr, VisionPending: vision.IsAvailable);

        Exception? visionError = null;
        if (vision.IsAvailable)
        {
            try
            {
                var (merged, usedVision) = Merge(await vision.ReadAsync(Open(pdf), ocrPages, ct), ocrPages);
                if (usedVision && VisibleChars(merged) > 0)
                    return new ScanResult(merged, TextSource.Vision);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                visionError = ex;
            }
        }

        return ocrError is not null
            ? new ScanResult("", TextSource.Ocr, FailureMessage: OcrFailedMessage, Error: ocrError, VisionError: visionError)
            : new ScanResult("", TextSource.Ocr, FailureMessage: NoTextFoundMessage, VisionError: visionError);
    }

    private async Task<(IReadOnlyList<string> Pages, Exception? Error)> TryOcrAsync(byte[] pdf, CancellationToken ct)
    {
        if (!ocr.IsAvailable) return ([], null);
        try
        {
            return (await ocr.RecognizeAsync(Open(pdf), ct), null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ([], ex); // the vision model can still read the scan without hints
        }
    }

    /// <summary>Per page: the vision text where there is one, otherwise the OCR text.</summary>
    private static (string Text, bool UsedVision) Merge(
        IReadOnlyList<string?> visionPages, IReadOnlyList<string> ocrPages)
    {
        var pages = new List<string>();
        var usedVision = false;
        for (var i = 0; i < Math.Max(visionPages.Count, ocrPages.Count); i++)
        {
            var fromVision = i < visionPages.Count ? visionPages[i] : null;
            if (fromVision is not null) usedVision = true;
            pages.Add(fromVision ?? (i < ocrPages.Count ? ocrPages[i] : string.Empty));
        }

        return (JoinPages(pages), usedVision);
    }

    private static string JoinPages(IEnumerable<string> pages) =>
        string.Join("\n\n", pages.Select(p => p.Trim()).Where(p => p.Length > 0));

    private static int VisibleChars(string text) => text.Count(c => !char.IsWhiteSpace(c));

    private static MemoryStream Open(byte[] pdf) => new(pdf, writable: false);

    private async Task<byte[]?> ReadAsync(string storedFileName, CancellationToken ct)
    {
        // Uploads are capped at 10 MB, and OCR needs the bytes a second time.
        await using var stream = await storage.OpenReadAsync(storedFileName, ct);
        if (stream is null) return null;

        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct);
        return buffer.ToArray();
    }

    private static ProcessingReport Fail(
        Document document, string message, Exception? error = null, Exception? visionError = null)
    {
        document.Status = DocumentStatus.Failed;
        document.ErrorMessage = message;
        document.ExtractedText = null;
        document.VisionPending = false;
        return new ProcessingReport(DocumentStatus.Failed, error, VisionError: visionError);
    }
}
