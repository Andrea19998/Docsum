using Docsum.Application.Abstractions;

namespace Docsum.Application.UnitTests.Fakes;

public class FakeChatCompletion : IChatCompletion
{
    public bool IsConfigured { get; set; } = true;
    public string Answer { get; set; } = "The deadline is 30.11.2026.";
    public Exception? Error { get; set; }

    public List<(string SystemPrompt, IReadOnlyList<ChatTurn> Messages)> Calls { get; } = [];

    public Task<string> CompleteAsync(
        string systemPrompt, IReadOnlyList<ChatTurn> messages, CancellationToken ct)
    {
        Calls.Add((systemPrompt, messages));
        return Error is null ? Task.FromResult(Answer) : Task.FromException<string>(Error);
    }
}
