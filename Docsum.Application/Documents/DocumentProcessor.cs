using Docsum.Application.Abstractions;
using Docsum.Domain;

namespace Docsum.Application.Documents;

public record ProcessingReport(
    DocumentStatus Status,
    Exception? Error = null,
    Exception? SummaryError = null,
    Exception? VisionError = null);

public record VisionUpgradeReport(bool Upgraded, Exception? VisionError = null, Exception? SummaryError = null);

public class DocumentProcessor(
    IFileStorage storage,
    IDocumentTextExtractor extractor,
    IOcrEngine ocr,
    IVisionReader vision,
    IDocumentSummarizer summarizer)
{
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
            summaryError = ex;
        }

        document.Status = DocumentStatus.Done;
        document.ErrorMessage = null;
        return new ProcessingReport(DocumentStatus.Done, SummaryError: summaryError, VisionError: visionError);
    }

    public async Task<VisionUpgradeReport> UpgradeWithVisionAsync(Document document, CancellationToken ct)
    {
        document.VisionPending = false;
        if (!vision.IsAvailable) return new VisionUpgradeReport(false);

        var pdf = await ReadAsync(document.StoredFileName, ct);
        if (pdf is null) return new VisionUpgradeReport(false);

        string merged;
        try
        {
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
            return ([], ex);
        }
    }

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
