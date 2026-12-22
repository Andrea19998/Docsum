using Docsum.Application.Abstractions;

namespace Docsum.Application.UnitTests.Fakes;

public class FakeOcrEngine : IOcrEngine
{
    public bool IsAvailable { get; set; } = true;

    public string Text
    {
        get => string.Join("\n\n", Pages);
        set => Pages = [value];
    }

    public IReadOnlyList<string> Pages { get; set; } = ["Finanzamt Berlin. Nachzahlung: 260 EUR bis 15.12.2026."];
    public Exception? Error { get; set; }
    public int Calls { get; private set; }

    public Task<IReadOnlyList<string>> RecognizeAsync(Stream pdf, CancellationToken ct)
    {
        Calls++;
        return Error is null ? Task.FromResult(Pages) : Task.FromException<IReadOnlyList<string>>(Error);
    }
}
