using System.Collections.Concurrent;
using Docsum.Application.Abstractions;
using Docsum.Domain;
using Microsoft.Extensions.Logging;

namespace Docsum.IntegrationTests.Infrastructure;

public record SentEmail(string To, string Subject, string Body);

public class CapturingEmailSender : IEmailSender
{
    public ConcurrentQueue<SentEmail> Sent { get; } = new();

    public Task SendAsync(string to, string subject, string body, CancellationToken ct)
    {
        Sent.Enqueue(new SentEmail(to, subject, body));
        return Task.CompletedTask;
    }
}

public class FixedBreachedPasswordChecker : IBreachedPasswordChecker
{
    public const string BreachedPassword = "this one was leaked";

    public Task<bool> IsBreachedAsync(string password, CancellationToken ct) =>
        Task.FromResult(password == BreachedPassword);
}

public class FixedSummarizer : IDocumentSummarizer
{
    public bool IsConfigured => true;

    public Task<string?> SummarizeAsync(string text, TextSource source, CancellationToken ct) =>
        Task.FromResult<string?>($"- Summary of {source} text");
}

public class NoOcrEngine : IOcrEngine
{
    public bool IsAvailable => false;

    public Task<IReadOnlyList<string>> RecognizeAsync(Stream pdf, CancellationToken ct) =>
        throw new InvalidOperationException("OCR is switched off in integration tests.");

    public Task<string> RecognizeImageAsync(ChatImage image, CancellationToken ct) =>
        throw new InvalidOperationException("OCR is switched off in integration tests.");
}

public class ControllableVisionReader : IVisionReader
{
    public bool IsAvailable => true;
    public IReadOnlyList<string?> Pages { get; set; } = ["Vision transcript of the letter"];
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Gate { get; private set; } = Open();

    public void CloseGate() => Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task<IReadOnlyList<string?>> ReadAsync(Stream pdf, IReadOnlyList<string> ocrPages, CancellationToken ct)
    {
        Started.TrySetResult();
        await Gate.Task.WaitAsync(ct);
        return Pages;
    }

    public Task<string?> ReadImageAsync(ChatImage image, string? ocrText, CancellationToken ct) =>
        Task.FromResult<string?>("1. Familienname ____");

    private static TaskCompletionSource Open()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        gate.SetResult();
        return gate;
    }
}

public class LogCapture : ILoggerProvider
{
    public ConcurrentQueue<string> Messages { get; } = new();

    public ILogger CreateLogger(string categoryName) => new Logger(Messages);
    public void Dispose() { }

    private sealed class Logger(ConcurrentQueue<string> messages) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel)) messages.Enqueue(formatter(state, exception));
        }
    }
}

public class EchoChatCompletion : IChatCompletion
{
    public bool IsConfigured => true;

    public Task<string> CompleteAsync(string systemPrompt, IReadOnlyList<ChatTurn> messages, CancellationToken ct) =>
        Task.FromResult($"Answer to: {messages[^1].Content}\n{systemPrompt}");
}
