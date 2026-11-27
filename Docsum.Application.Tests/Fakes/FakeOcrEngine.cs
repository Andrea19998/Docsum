using Docsum.Application.Abstractions;

namespace Docsum.Application.Tests.Fakes;

public class FakeOcrEngine : IOcrEngine
{
    public bool IsAvailable { get; set; } = true;
    public string Text { get; set; } = "Finanzamt Berlin. Nachzahlung: 260 EUR bis 15.12.2026.";
    public Exception? Error { get; set; }
    public int Calls { get; private set; }

    public Task<string> RecognizeAsync(Stream pdf, CancellationToken ct)
    {
        Calls++;
        return Error is null ? Task.FromResult(Text) : Task.FromException<string>(Error);
    }
}
