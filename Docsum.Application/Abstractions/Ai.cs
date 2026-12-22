using Docsum.Domain;

namespace Docsum.Application.Abstractions;

public record ChatImage(byte[] Data, string MediaType);

public record ChatTurn(string Role, string Content, IReadOnlyList<ChatImage>? Images = null);

public interface IChatCompletion
{
    bool IsConfigured { get; }

    Task<string> CompleteAsync(
        string systemPrompt, IReadOnlyList<ChatTurn> messages, CancellationToken ct);
}

public record PdfText(string Text, int PageCount);

public interface IDocumentTextExtractor
{
    Task<PdfText> ExtractAsync(Stream pdf, CancellationToken ct);
}

public interface IOcrEngine
{
    bool IsAvailable { get; }

    Task<IReadOnlyList<string>> RecognizeAsync(Stream pdf, CancellationToken ct);

    Task<string> RecognizeImageAsync(ChatImage image, CancellationToken ct);
}

public interface IVisionReader
{
    bool IsAvailable { get; }

    Task<IReadOnlyList<string?>> ReadAsync(Stream pdf, IReadOnlyList<string> ocrPages, CancellationToken ct);

    Task<string?> ReadImageAsync(ChatImage image, string? ocrText, CancellationToken ct);
}

public interface IDocumentSummarizer
{
    bool IsConfigured { get; }

    Task<string?> SummarizeAsync(string text, TextSource source, CancellationToken ct);
}
