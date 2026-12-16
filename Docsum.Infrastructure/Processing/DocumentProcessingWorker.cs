using Docsum.Application.Documents;
using Docsum.Domain;
using Docsum.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Docsum.Infrastructure.Processing;

/// <summary>
/// Picks up newly uploaded documents and hands them to <see cref="DocumentProcessor"/>.
/// Polling keeps uploads fast and survives restarts; a queue can replace it later.
/// </summary>
public class DocumentProcessingWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<DocumentProcessingWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(3);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await ResumeInterruptedAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessPendingAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Document processing loop failed");
            }

            try
            {
                await Task.Delay(PollInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    /// <summary>
    /// A shutdown during processing (OCR can take a while) leaves documents in Processing,
    /// which nothing would ever pick up again. Queue them once more on startup.
    /// </summary>
    private async Task ResumeInterruptedAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var resumed = await db.Documents
                .Where(d => d.Status == DocumentStatus.Processing)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, DocumentStatus.Uploaded), ct);

            if (resumed > 0)
                logger.LogInformation("Re-queued {Count} document(s) interrupted during processing", resumed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Could not re-queue interrupted documents");
        }
    }

    private async Task ProcessPendingAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var pending = await db.Documents
            .Where(d => d.Status == DocumentStatus.Uploaded)
            .OrderBy(d => d.Id)
            .Take(3)
            .ToListAsync(ct);

        if (pending.Count == 0) return;

        var processor = scope.ServiceProvider.GetRequiredService<DocumentProcessor>();

        foreach (var document in pending)
        {
            document.Status = DocumentStatus.Processing;
            await db.SaveChangesAsync(ct);

            var report = await processor.ProcessAsync(document, ct);

            if (report.Status == DocumentStatus.Failed)
                logger.LogWarning(report.Error, "Processing failed for document {Id}: {Message}",
                    document.Id, document.ErrorMessage);
            else if (document.TextSource != TextSource.PdfText)
                logger.LogInformation("Document {Id} read from a scan with {Source} ({Chars} characters)",
                    document.Id, document.TextSource, document.ExtractedText?.Length ?? 0);

            if (report.VisionError is not null)
                logger.LogWarning(report.VisionError,
                    "Vision reading failed for document {Id}; OCR text was used instead", document.Id);

            if (report.SummaryError is not null)
                logger.LogWarning(report.SummaryError, "Summary generation failed for document {Id}", document.Id);

            await db.SaveChangesAsync(ct);
        }
    }
}
