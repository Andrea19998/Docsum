using Docsum.Application.Documents;
using Docsum.Domain;
using Docsum.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Docsum.Infrastructure.Processing;

public class VisionUpgradeWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<VisionUpgradeWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var worked = false;
            try
            {
                worked = await UpgradeNextAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Vision upgrade loop failed");
            }

            if (worked) continue; 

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

    private async Task<bool> UpgradeNextAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var document = await db.Documents.AsNoTracking()
            .Where(d => d.VisionPending && d.Status == DocumentStatus.Done)
            .OrderBy(d => d.Id)
            .FirstOrDefaultAsync(ct);
        if (document is null) return false;

        var processor = scope.ServiceProvider.GetRequiredService<DocumentProcessor>();
        logger.LogInformation("Improving document {Id} with the vision model", document.Id);

        var report = await processor.UpgradeWithVisionAsync(document, ct);

        var stillPending = db.Documents.Where(d =>
            d.Id == document.Id && d.VisionPending && d.Status == DocumentStatus.Done);

        var saved = report.Upgraded
            ? await stillPending.ExecuteUpdateAsync(s => s
                .SetProperty(d => d.ExtractedText, document.ExtractedText)
                .SetProperty(d => d.TextSource, document.TextSource)
                .SetProperty(d => d.Summary, document.Summary)
                .SetProperty(d => d.VisionPending, false), ct)
            : await stillPending.ExecuteUpdateAsync(s => s.SetProperty(d => d.VisionPending, false), ct);

        if (saved == 0)
            logger.LogInformation("Document {Id} changed during its vision upgrade; result discarded", document.Id);
        else if (report.Upgraded)
            logger.LogInformation("Document {Id} read from a scan with Vision ({Chars} characters)",
                document.Id, document.ExtractedText?.Length ?? 0);

        if (report.VisionError is not null)
            logger.LogWarning(report.VisionError,
                "Vision reading failed for document {Id}; the OCR text is kept", document.Id);
        if (report.SummaryError is not null)
            logger.LogWarning(report.SummaryError,
                "New summary failed for document {Id}; the OCR-based summary is kept", document.Id);

        return true;
    }
}
