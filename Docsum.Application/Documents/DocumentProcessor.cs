using Docsum.Application.Abstractions;
using Docsum.Domain;

namespace Docsum.Application.Documents;

/// <summary>What happened while processing, so the caller can log failures.</summary>
public record ProcessingReport(DocumentStatus Status, Exception? Error = null, Exception? SummaryError = null);

/// <summary>
/// Turns an uploaded PDF into text (falling back to OCR for scans) and an optional summary.
/// Mutates the document; the caller persists it.
/// </summary>
public class DocumentProcessor(
    IFileStorage storage,
    IDocumentTextExtractor extractor,
    IOcrEngine ocr,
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
        var pdf = await ReadAsync(document.StoredFileName, ct);
        if (pdf is null) return Fail(document, MissingFileMessage);

        PdfText extracted;
        try
        {
            extracted = await extractor.ExtractAsync(new MemoryStream(pdf, writable: false), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Fail(document, UnreadableMessage, ex);
        }

        var text = extracted.Text.Trim();
        var source = TextSource.PdfText;

        if (LooksScanned(extracted))
        {
            if (!ocr.IsAvailable) return Fail(document, OcrUnavailableMessage);

            string recognised;
            try
            {
                recognised = (await ocr.RecognizeAsync(new MemoryStream(pdf, writable: false), ct)).Trim();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Fail(document, OcrFailedMessage, ex);
            }

            if (VisibleChars(recognised) == 0) return Fail(document, NoTextFoundMessage);

            text = recognised;
            source = TextSource.Ocr;
        }

        document.ExtractedText = text;
        document.TextSource = source;

        Exception? summaryError = null;
        try
        {
            document.Summary = await summarizer.SummarizeAsync(text, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The text is usable without a summary (quota, network); the user can regenerate later.
            summaryError = ex;
        }

        document.Status = DocumentStatus.Done;
        document.ErrorMessage = null;
        return new ProcessingReport(DocumentStatus.Done, SummaryError: summaryError);
    }

    public static bool LooksScanned(PdfText pdf) =>
        VisibleChars(pdf.Text) < MinCharsPerPage * Math.Max(1, pdf.PageCount);

    private static int VisibleChars(string text) => text.Count(c => !char.IsWhiteSpace(c));

    private async Task<byte[]?> ReadAsync(string storedFileName, CancellationToken ct)
    {
        // Uploads are capped at 10 MB, and OCR needs the bytes a second time.
        await using var stream = await storage.OpenReadAsync(storedFileName, ct);
        if (stream is null) return null;

        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct);
        return buffer.ToArray();
    }

    private static ProcessingReport Fail(Document document, string message, Exception? error = null)
    {
        document.Status = DocumentStatus.Failed;
        document.ErrorMessage = message;
        document.ExtractedText = null;
        return new ProcessingReport(DocumentStatus.Failed, error);
    }
}
