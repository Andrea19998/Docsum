using System.Net;
using System.Net.Http.Json;
using Docsum.Domain;
using Docsum.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Docsum.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public class VisionUpgradeTests(PostgresContainer postgres) : IAsyncLifetime
{
    private DocsumApp _app = null!;
    private HttpClient _anna = null!;

    public async Task InitializeAsync()
    {
        _app = await DocsumApp.StartAsync(postgres);
        _anna = await _app.SignedInBrowserAsync("anna@example.com");
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task ScanAwaitingVision_GetsTheVisionTextAndANewSummary()
    {
        var id = await AddScanAwaitingVisionAsync();

        DocumentResponse? doc = null;
        await Eventually.TrueAsync(async () =>
        {
            doc = await _anna.GetFromJsonAsync<DocumentResponse>($"/api/documents/{id}");
            return !doc!.VisionPending;
        }, what: "the vision upgrade");

        Assert.Equal("Vision", doc!.TextSource);
        Assert.Equal("Vision transcript of the letter", await DocumentAccessTests.StoredTextAsync(_app, id));
        Assert.Equal("- Summary of Vision text", doc.Summary);
    }

    [Fact]
    public async Task ReprocessDuringTheUpgrade_DiscardsTheStaleVisionResult()
    {
        _app.Vision.CloseGate();
        var id = await AddScanAwaitingVisionAsync();
        await _app.Vision.Started.Task.WaitAsync(TimeSpan.FromSeconds(20));

        Assert.Equal(HttpStatusCode.OK, (await _anna.PostAsync($"/api/documents/{id}/reprocess", null)).StatusCode);
        _app.Vision.Gate.SetResult();

        await _app.WaitForLogAsync($"Document {id} changed during its vision upgrade; result discarded");
        var doc = await DocumentAccessTests.WaitUntilDoneAsync(_anna, id);
        Assert.Equal("PdfText", doc.TextSource);
        Assert.DoesNotContain("Vision transcript", await DocumentAccessTests.StoredTextAsync(_app, id));
    }

    [Fact]
    public async Task DeleteDuringTheUpgrade_DoesNotResurrectTheDocument()
    {
        _app.Vision.CloseGate();
        var id = await AddScanAwaitingVisionAsync();
        await _app.Vision.Started.Task.WaitAsync(TimeSpan.FromSeconds(20));

        Assert.Equal(HttpStatusCode.NoContent, (await _anna.DeleteAsync($"/api/documents/{id}")).StatusCode);
        _app.Vision.Gate.SetResult();

        await _app.WaitForLogAsync($"Document {id} changed during its vision upgrade; result discarded");
        await using var db = _app.CreateDbContext();
        Assert.False(await db.Documents.AnyAsync(d => d.Id == id));
    }

    private async Task<int> AddScanAwaitingVisionAsync()
    {
        var storedName = $"{Guid.NewGuid():N}.pdf";
        Directory.CreateDirectory(_app.StoragePath);
        await File.WriteAllBytesAsync(Path.Combine(_app.StoragePath, storedName), TestPdf.WithText());

        await using var db = _app.CreateDbContext();
        var user = await db.Users.SingleAsync(u => u.Email == "anna@example.com");
        var document = new Document
        {
            UserId = user.Id, FileName = "scan.pdf", StoredFileName = storedName, SizeBytes = 1000,
            Status = DocumentStatus.Done, TextSource = TextSource.Ocr, VisionPending = true,
            ExtractedText = "Flnanzamt Berlln, 26O EUR", Summary = "- Summary of Ocr text"
        };
        db.Documents.Add(document);
        await db.SaveChangesAsync();
        return document.Id;
    }
}
