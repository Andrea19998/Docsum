using Docsum.Application.Abstractions;

namespace Docsum.Application.UnitTests.Fakes;

public class FakeVisionReader : IVisionReader
{
    public bool IsAvailable { get; set; }
    public IReadOnlyList<string?> Pages { get; set; } = ["Finanzamt Berlin\nNachzahlung: 260,00 EUR bis 15.12.2026"];
    public Exception? Error { get; set; }

    public int Calls { get; private set; }
    public IReadOnlyList<string>? ReceivedOcrPages { get; private set; }
    public string? ImageText { get; set; } = "Vision text of the photo";
    public string? ReceivedImageHint { get; private set; }

    public Task<string?> ReadImageAsync(ChatImage image, string? ocrText, CancellationToken ct)
    {
        ReceivedImageHint = ocrText;
        return Error is null ? Task.FromResult(ImageText) : Task.FromException<string?>(Error);
    }

    public Task<IReadOnlyList<string?>> ReadAsync(Stream pdf, IReadOnlyList<string> ocrPages, CancellationToken ct)
    {
        Calls++;
        ReceivedOcrPages = ocrPages;
        return Error is null ? Task.FromResult(Pages) : Task.FromException<IReadOnlyList<string?>>(Error);
    }
}
