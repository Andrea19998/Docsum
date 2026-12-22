using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Docsum.IntegrationTests.Infrastructure;

namespace Docsum.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public class ChatAttachmentTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private DocsumApp _app = null!;

    public async Task InitializeAsync() => _app = await DocsumApp.StartAsync(postgres);
    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task ChatPhoto_IsAnswered_Kept_Private_AndDeletedWithTheLetter()
    {
        var anna = await _app.SignedInBrowserAsync("anna@example.com");
        var ben = await _app.SignedInBrowserAsync("ben@example.com");
        var id = await DocumentAccessTests.UploadAsync(anna, TestPdf.WithText());
        await DocumentAccessTests.WaitUntilDoneAsync(anna, id);

        var photo = new ByteArrayContent(Png);
        photo.Headers.ContentType = new MediaTypeHeaderValue("text/html");
        var response = await anna.PostAsync($"/api/documents/{id}/chat", new MultipartFormDataContent
        {
            { new StringContent("What goes in field 1?"), "question" }, { photo, "files", "form.png" }
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("1. Familienname ____", await response.Content.ReadAsStringAsync());

        var history = (await anna.GetFromJsonAsync<List<Message>>($"/api/documents/{id}/chat"))!;
        Assert.Equal(["user", "assistant"], history.Select(m => m.Role));
        Assert.Equal("What goes in field 1?", history[0].Content);
        var attachment = Assert.Single(history[0].Attachments);
        var url = $"/api/documents/{id}/chat/attachments/{attachment.Id}";

        var file = await anna.GetAsync(url);
        Assert.Equal("image/png", file.Content.Headers.ContentType!.MediaType);
        Assert.Equal(Png, await file.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await ben.GetAsync(url)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await anna.DeleteAsync($"/api/documents/{id}")).StatusCode);
        Assert.Empty(Directory.EnumerateFiles(_app.StoragePath));
        Assert.Equal(HttpStatusCode.NotFound, (await anna.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task ChatQuestion_WithoutFiles_StillWorks()
    {
        var anna = await _app.SignedInBrowserAsync("anna@example.com");
        var id = await DocumentAccessTests.UploadAsync(anna, TestPdf.WithText());
        await DocumentAccessTests.WaitUntilDoneAsync(anna, id);

        var response = await anna.PostAsync($"/api/documents/{id}/chat",
            new MultipartFormDataContent { { new StringContent("Deadline?"), "question" } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Deadline?", (await response.Content.ReadFromJsonAsync<Exchange>())!.Assistant.Content);
    }

    private record Exchange(Message User, Message Assistant);
    private record Message(int Id, string Role, string Content, List<Attachment> Attachments);
    private record Attachment(int Id, string FileName, string MediaType);
}
