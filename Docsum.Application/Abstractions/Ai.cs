using Docsum.Domain;

namespace Docsum.Application.Abstractions;

/// <summary>An image attached to a chat turn, e.g. a scanned page for a vision model.</summary>
public record ChatImage(byte[] Data, string MediaType);

public record ChatTurn(string Role, string Content, IReadOnlyList<ChatImage>? Images = null);

public interface IChatCompletion
{
    /// <summary>False when no API key/model/base URL is configured; callers should degrade gracefully.</summary>
    bool IsConfigured { get; }

    Task<string> CompleteAsync(
        string systemPrompt, IReadOnlyList<ChatTurn> messages, CancellationToken ct);
}

/// <summary>Text from the PDF's own text layer; empty for scanned images.</summary>
public record PdfText(string Text, int PageCount);

public interface IDocumentTextExtractor
{
    Task<PdfText> ExtractAsync(Stream pdf, CancellationToken ct);
}

/// <summary>Recognises text in scanned PDFs that have no text layer. Runs locally.</summary>
public interface IOcrEngine
{
    /// <summary>False when OCR is disabled or its tools are not installed.</summary>
    bool IsAvailable { get; }

    /// <summary>The text of each page, in page order.</summary>
    Task<IReadOnlyList<string>> RecognizeAsync(Stream pdf, CancellationToken ct);
}

/// <summary>
/// Reads scanned pages with an AI vision model. Better than OCR at layout, numbers and
/// checkboxes, but the page images leave the machine.
/// </summary>
public interface IVisionReader
{
    /// <summary>False when disabled or no model/key is configured.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// One entry per page it attempted, in page order; null for a page it could not read
    /// (the caller then uses the OCR text). The OCR text of each page, if any, is sent as a hint.
    /// </summary>
    Task<IReadOnlyList<string?>> ReadAsync(Stream pdf, IReadOnlyList<string> ocrPages, CancellationToken ct);
}

public interface IDocumentSummarizer
{
    /// <summary>False when no provider is configured; callers should skip instead of calling.</summary>
    bool IsConfigured { get; }

    /// <summary>Returns null when AI is not configured; extraction still succeeds.</summary>
    /// <param name="source">Text from a scan gets extra caution about recognition errors.</param>
    Task<string?> SummarizeAsync(string text, TextSource source, CancellationToken ct);
}
