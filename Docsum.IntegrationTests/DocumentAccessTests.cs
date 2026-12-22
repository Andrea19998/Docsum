using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Docsum.IntegrationTests.Infrastructure;

namespace Docsum.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public class DocumentAccessTests(PostgresContainer postgres) : IAsyncLifetime
{
    private DocsumApp _app = null!;

    public async Task InitializeAsync() => _app = await DocsumApp.StartAsync(postgres);
    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task UploadedTextPdf_IsProcessedByTheWorker_AndSummarised()
    {
        var anna = await _app.SignedInBrowserAsync("anna@example.com");

        var id = await UploadAsync(anna, TestPdf.WithText());

        var doc = await WaitUntilDoneAsync(anna, id);
        Assert.Equal("PdfText", doc.TextSource);
        Assert.Contains("tax arrears of 260 EUR", await StoredTextAsync(_app, id));
        Assert.Equal("- Summary of PdfText text", doc.Summary);
        Assert.False(doc.VisionPending);
    }

    [Fact]
    public async Task Letter_OpensInTheBrowser()
    {
        var anna = await _app.SignedInBrowserAsync("anna@example.com");
        var pdf = TestPdf.WithText();
        var upload = await anna.PostAsync("/api/documents", Form("Bescheid für März.pdf", pdf));
        var id = (await upload.Content.ReadFromJsonAsync<DocumentResponse>())!.Id;

        var response = await anna.GetAsync($"/api/documents/{id}/file");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal("inline", response.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal("Bescheid für März.pdf", response.Content.Headers.ContentDisposition.FileNameStar);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal(pdf, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task NonPdf_IsRejected()
    {
        var anna = await _app.SignedInBrowserAsync("anna@example.com");

        var response = await anna.PostAsync("/api/documents", Form("notes.pdf", "just text, renamed"u8.ToArray()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Only PDF files", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task OtherUsers_CannotSeeOrTouchADocument()
    {
        var anna = await _app.SignedInBrowserAsync("anna@example.com");
        var ben = await _app.SignedInBrowserAsync("ben@example.com");
        var id = await UploadAsync(anna, TestPdf.WithText());

        Assert.Empty((await ben.GetFromJsonAsync<List<DocumentResponse>>("/api/documents"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await ben.GetAsync($"/api/documents/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ben.GetAsync($"/api/documents/{id}/file")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ben.GetAsync($"/api/documents/{id}/chat")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ben.PostAsync($"/api/documents/{id}/reprocess", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ben.PostAsync($"/api/documents/{id}/summarize", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await ben.PatchAsJsonAsync($"/api/documents/{id}", new { folderId = (int?)null })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ben.DeleteAsync($"/api/documents/{id}")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await anna.GetAsync($"/api/documents/{id}")).StatusCode);
    }

    [Theory]
    [InlineData("GET", "/api/documents")]
    [InlineData("GET", "/api/documents/1")]
    [InlineData("GET", "/api/documents/1/file")]
    [InlineData("GET", "/api/documents/1/chat/attachments/1")]
    [InlineData("POST", "/api/documents/1/chat")]
    [InlineData("GET", "/api/folders")]
    public async Task SignedOutRequests_Get401(string method, string url)
    {
        var response = await _app.CreateBrowser().SendAsync(new HttpRequestMessage(new HttpMethod(method), url));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task DeletingADocument_RemovesTheStoredFile()
    {
        var anna = await _app.SignedInBrowserAsync("anna@example.com");
        var id = await UploadAsync(anna, TestPdf.WithText());
        await using (var db = _app.CreateDbContext())
            Assert.True(File.Exists(Path.Combine(_app.StoragePath, db.Documents.Single(d => d.Id == id).StoredFileName)));

        Assert.Equal(HttpStatusCode.NoContent, (await anna.DeleteAsync($"/api/documents/{id}")).StatusCode);

        Assert.Empty(Directory.EnumerateFiles(_app.StoragePath));
        Assert.Equal(HttpStatusCode.NotFound, (await anna.GetAsync($"/api/documents/{id}")).StatusCode);
    }

    internal static async Task<int> UploadAsync(HttpClient browser, byte[] pdf)
    {
        var response = await browser.PostAsync("/api/documents", Form("letter.pdf", pdf));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<DocumentResponse>())!.Id;
    }

    internal static async Task<DocumentResponse> WaitUntilDoneAsync(HttpClient browser, int id)
    {
        DocumentResponse? doc = null;
        await Eventually.TrueAsync(async () =>
        {
            doc = await browser.GetFromJsonAsync<DocumentResponse>($"/api/documents/{id}");
            return doc!.Status is "Done" or "Failed";
        }, what: $"document {id} to be processed");
        Assert.Equal("Done", doc!.Status);
        return doc;
    }

    internal static async Task<string?> StoredTextAsync(DocsumApp app, int id)
    {
        await using var db = app.CreateDbContext();
        return db.Documents.Single(d => d.Id == id).ExtractedText;
    }

    private static MultipartFormDataContent Form(string fileName, byte[] bytes)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        return new MultipartFormDataContent { { file, "file", fileName } };
    }
}

public record DocumentResponse(
    int Id, string Status, string? Summary, string? TextSource, bool VisionPending);
