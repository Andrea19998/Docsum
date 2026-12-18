using Docsum.Application.Abstractions;

namespace Docsum.Application.UnitTests.Fakes;

public class FakeTextExtractor : IDocumentTextExtractor
{
    public PdfText Result { get; set; } = new("Sehr geehrte Frau Muster, bitte zahlen Sie 120 EUR bis zum 30.11.2026.", 1);
    public Exception? Error { get; set; }

    public Task<PdfText> ExtractAsync(Stream pdf, CancellationToken ct) =>
        Error is null ? Task.FromResult(Result) : Task.FromException<PdfText>(Error);
}
