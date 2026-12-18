using Docsum.Application.Abstractions;

namespace Docsum.Application.UnitTests.Fakes;

/// <summary>Off by default, so tests that don't care about vision see the plain OCR path.</summary>
public class FakeVisionReader : IVisionReader
{
    public bool IsAvailable { get; set; }
    public IReadOnlyList<string?> Pages { get; set; } = ["Finanzamt Berlin\nNachzahlung: 260,00 EUR bis 15.12.2026"];
    public Exception? Error { get; set; }

    public int Calls { get; private set; }
    public IReadOnlyList<string>? ReceivedOcrPages { get; private set; }

    public Task<IReadOnlyList<string?>> ReadAsync(Stream pdf, IReadOnlyList<string> ocrPages, CancellationToken ct)
    {
        Calls++;
        ReceivedOcrPages = ocrPages;
        return Error is null ? Task.FromResult(Pages) : Task.FromException<IReadOnlyList<string?>>(Error);
    }
}
