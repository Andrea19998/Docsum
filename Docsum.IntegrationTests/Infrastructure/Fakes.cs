using System.Collections.Concurrent;
using Docsum.Application.Abstractions;
using Docsum.Domain;
using Microsoft.Extensions.Logging;

namespace Docsum.IntegrationTests.Infrastructure;

public record SentEmail(string To, string Subject, string Body);

/// <summary>Keeps emails instead of sending them, so tests can follow confirmation links.</summary>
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

/// <summary>No AI calls in tests: every summary is this fixed text, tagged with where the text came from.</summary>
public class FixedSummarizer : IDocumentSummarizer
{
    public bool IsConfigured => true;

    public Task<string?> SummarizeAsync(string text, TextSource source, CancellationToken ct) =>
        Task.FromResult<string?>($"- Summary of {source} text");
}

/// <summary>Tesseract switched off, so tests don't depend on it being installed.</summary>
public class NoOcrEngine : IOcrEngine
{
    public bool IsAvailable => false;

    public Task<IReadOnlyList<string>> RecognizeAsync(Stream pdf, CancellationToken ct) =>
        throw new InvalidOperationException("OCR is switched off in integration tests.");
}

/// <summary>
/// A vision reader the test controls. It waits at <see cref="Gate"/> (open unless the test closes it),
/// so a test can change the document while an upgrade is in flight.
/// </summary>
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

    private static TaskCompletionSource Open()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        gate.SetResult();
        return gate;
    }
}

/// <summary>Collects log messages so tests can wait for something the background workers did.</summary>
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
