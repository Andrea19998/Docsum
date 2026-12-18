using Docsum.Application.Abstractions;
using Docsum.Domain;

namespace Docsum.Application.UnitTests.Fakes;

public class FakeDocumentSummarizer : IDocumentSummarizer
{
    public bool IsConfigured { get; set; } = true;
    public string? Summary { get; set; } = "- Pay 120 EUR by 30.11.2026.";
    public Exception? Error { get; set; }

    public List<string> Calls { get; } = [];
    public List<TextSource> Sources { get; } = [];

    public Task<string?> SummarizeAsync(string text, TextSource source, CancellationToken ct)
    {
        Calls.Add(text);
        Sources.Add(source);
        return Error is null
            ? Task.FromResult(Summary)
            : Task.FromException<string?>(Error);
    }
}
