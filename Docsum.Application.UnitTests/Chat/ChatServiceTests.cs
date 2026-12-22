using Docsum.Application.Chat;
using Docsum.Application.UnitTests.Fakes;
using Docsum.Domain;

namespace Docsum.Application.UnitTests.Chat;

public class ChatServiceTests
{
    private readonly FakeDocumentRepository _documents = new();
    private readonly FakeChatMessageRepository _messages = new();
    private readonly FakeChatCompletion _completion = new();
    private readonly FakeFileStorage _storage = new();
    private readonly FakeTextExtractor _extractor = new();
    private readonly FakeOcrEngine _ocr = new();
    private readonly FakeVisionReader _vision = new() { IsAvailable = true };
    private readonly ChatService _sut;

    private const int UserId = 1;
    private const int OtherUserId = 2;

    public ChatServiceTests()
    {
        _sut = new ChatService(_documents, _messages, _completion, _storage,
            new ChatAttachmentReader(_extractor, _ocr, _vision));
    }

    private Document AddDocument(int userId = UserId, DocumentStatus status = DocumentStatus.Done) =>
        AddDocumentWith(new Document
        {
            Id = _documents.Items.Count + 1,
            UserId = userId,
            FileName = "letter.pdf",
            StoredFileName = "stored.pdf",
            ExtractedText = "Zahlungsfrist: 30.11.2026",
            Status = status
        });

    private Document AddDocumentWith(Document document)
    {
        _documents.Items.Add(document);
        return document;
    }

    [Fact]
    public async Task Ask_WithAnswer_SavesBothMessages()
    {
        var doc = AddDocument();

        var outcome = await _sut.AskAsync(
            UserId, doc.Id, new AskRequest("What is the deadline?"), CancellationToken.None);

        Assert.True(outcome.Success);
        Assert.Equal("The deadline is 30.11.2026.", outcome.Value!.Assistant.Content);
        Assert.Equal(2, _messages.Items.Count);
        Assert.Equal(ChatRole.User, _messages.Items[0].Role);
        Assert.Equal(ChatRole.Assistant, _messages.Items[1].Role);
    }

    [Fact]
    public async Task Ask_PassesLetterTextToTheModel()
    {
        var doc = AddDocument();

        await _sut.AskAsync(
            UserId, doc.Id, new AskRequest("What is the deadline?"), CancellationToken.None);

        var call = Assert.Single(_completion.Calls);
        Assert.Contains("Zahlungsfrist", call.SystemPrompt);
        Assert.Equal("What is the deadline?", LastUserTurn);
    }

    [Fact]
    public async Task Ask_WhenAiNotConfigured_ReturnsUnavailable_AndSavesNothing()
    {
        _completion.IsConfigured = false;
        var doc = AddDocument();

        var outcome = await _sut.AskAsync(
            UserId, doc.Id, new AskRequest("Question?"), CancellationToken.None);

        Assert.Equal(ChatError.AiUnavailable, outcome.Error);
        Assert.Empty(_messages.Items);
    }

    [Fact]
    public async Task Ask_WhileProcessing_ReturnsNotReady()
    {
        var doc = AddDocument(status: DocumentStatus.Processing);

        var outcome = await _sut.AskAsync(
            UserId, doc.Id, new AskRequest("Question?"), CancellationToken.None);

        Assert.Equal(ChatError.NotReady, outcome.Error);
    }

    [Fact]
    public async Task Ask_DoneButNoText_ReturnsNoText()
    {
        var doc = AddDocument();
        doc.ExtractedText = "";

        var outcome = await _sut.AskAsync(
            UserId, doc.Id, new AskRequest("Question?"), CancellationToken.None);

        Assert.Equal(ChatError.NoText, outcome.Error);
        Assert.Empty(_completion.Calls);
    }

    [Theory]
    [InlineData(TextSource.Ocr)]
    [InlineData(TextSource.Vision)]
    public async Task Ask_ScannedDocument_WarnsModelAboutRecognitionErrors(TextSource source)
    {
        var doc = AddDocument();
        doc.TextSource = source;

        await _sut.AskAsync(UserId, doc.Id, new AskRequest("Deadline?"), CancellationToken.None);

        Assert.Contains("recognised from a scan", Assert.Single(_completion.Calls).SystemPrompt);
    }

    [Fact]
    public async Task Ask_TextPdf_DoesNotWarnAboutScans()
    {
        var doc = AddDocument();

        await _sut.AskAsync(UserId, doc.Id, new AskRequest("Deadline?"), CancellationToken.None);

        Assert.DoesNotContain("recognised from a scan", Assert.Single(_completion.Calls).SystemPrompt);
    }

    [Fact]
    public async Task Ask_EmptyQuestion_ReturnsInvalid()
    {
        var doc = AddDocument();

        var outcome = await _sut.AskAsync(
            UserId, doc.Id, new AskRequest("   "), CancellationToken.None);

        Assert.Equal(ChatError.Invalid, outcome.Error);
    }

    [Fact]
    public async Task Ask_ForeignDocument_ReturnsNotFound()
    {
        var doc = AddDocument(userId: OtherUserId);

        var outcome = await _sut.AskAsync(
            UserId, doc.Id, new AskRequest("Question?"), CancellationToken.None);

        Assert.Equal(ChatError.NotFound, outcome.Error);
    }

    [Fact]
    public async Task History_ReturnsSavedMessages()
    {
        var doc = AddDocument();
        await _sut.AskAsync(UserId, doc.Id, new AskRequest("Q1"), CancellationToken.None);

        var history = await _sut.HistoryAsync(UserId, doc.Id, CancellationToken.None);

        Assert.NotNull(history);
        Assert.Equal(2, history!.Count);
        Assert.Equal("user", history[0].Role);
        Assert.Equal("assistant", history[1].Role);
    }

    [Fact]
    public async Task History_ForeignDocument_ReturnsNull()
    {
        var doc = AddDocument(userId: OtherUserId);

        var history = await _sut.HistoryAsync(UserId, doc.Id, CancellationToken.None);

        Assert.Null(history);
    }

    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
    private static readonly byte[] Pdf = "%PDF-1.7 form"u8.ToArray();

    private Task<ChatOutcome> AskWithAsync(Document doc, params ChatFile[] files) =>
        _sut.AskAsync(UserId, doc.Id, new AskRequest("How do I fill this in?", files), CancellationToken.None);

    private string LastUserTurn
    {
        get
        {
            var content = _completion.Calls[^1].Messages[^1].Content;
            var rule = ChatService.LanguageRule + "\n\n";
            Assert.Contains(rule, content);
            return content.Replace(rule, string.Empty);
        }
    }

    private string LastSystemPrompt => _completion.Calls[^1].SystemPrompt;

    [Fact]
    public async Task Ask_WithPhoto_GivesItsTextToTheModel_AndStoresTheFile()
    {
        var doc = AddDocument();

        var outcome = await AskWithAsync(doc, new ChatFile("C:/tmp/form.jpg", Jpeg));

        Assert.True(outcome.Success);
        Assert.Contains("<attachment name=\"form.jpg\">\nVision text of the photo", LastSystemPrompt);
        Assert.Equal("[Attached file: form.jpg]\nHow do I fill this in?", LastUserTurn);
        Assert.Equal("OCR text of the photo", _vision.ReceivedImageHint);
        var attachment = Assert.Single(_messages.Items[0].Attachments);
        Assert.Equal(Jpeg, _storage.Files[attachment.StoredFileName]);
        Assert.Equal("How do I fill this in?", outcome.Value!.User.Content);
        Assert.Equal(new ChatAttachmentDto(attachment.Id, "form.jpg", "image/jpeg"),
            Assert.Single(outcome.Value.User.Attachments));
    }

    [Fact]
    public async Task Ask_FollowUp_StillKnowsTheEarlierPhoto()
    {
        var doc = AddDocument();
        await AskWithAsync(doc, new ChatFile("form.jpg", Jpeg));

        await _sut.AskAsync(UserId, doc.Id, new AskRequest("And field 5?"), CancellationToken.None);

        Assert.Contains("Vision text of the photo", LastSystemPrompt);
        Assert.Equal("And field 5?", LastUserTurn);
    }

    [Fact]
    public async Task Ask_ManyQuestionsLater_StillKnowsTheForm()
    {
        var doc = AddDocument();
        await AskWithAsync(doc, new ChatFile("form.jpg", Jpeg));

        for (var field = 2; field <= 12; field++)
            await _sut.AskAsync(UserId, doc.Id, new AskRequest($"And field {field}?"), CancellationToken.None);

        Assert.Contains("Vision text of the photo", LastSystemPrompt);
        Assert.DoesNotContain(_completion.Calls[^1].Messages, m => m.Content.Contains("form.jpg"));
    }

    [Fact]
    public async Task Ask_LongLetterWithLongAttachments_ShortensTheLetter()
    {
        var doc = AddDocument();
        doc.ExtractedText = new string('x', 20000);
        await _sut.AskAsync(UserId, doc.Id, new AskRequest("Deadline?"), CancellationToken.None);
        Assert.Contains(new string('x', 15000), LastSystemPrompt);

        _vision.ImageText = new string('b', 6000);
        await AskWithAsync(doc, new ChatFile("page1.jpg", Jpeg), new ChatFile("page2.jpg", Jpeg));

        Assert.Contains(new string('x', 8000), LastSystemPrompt);
        Assert.DoesNotContain(new string('x', 9000), LastSystemPrompt);
        Assert.Contains(new string('b', 6000), LastSystemPrompt);
    }

    [Fact]
    public async Task Ask_AfterLongAnswers_KeepsTheRequestSmall()
    {
        var doc = AddDocument();
        doc.ExtractedText = new string('x', 20000);
        _completion.Answer = new string('y', 3000);
        _vision.ImageText = new string('b', 6000);
        await AskWithAsync(doc, new ChatFile("form.jpg", Jpeg));
        for (var i = 0; i < 6; i++)
            await _sut.AskAsync(UserId, doc.Id, new AskRequest($"And field {i}?"), CancellationToken.None);

        var (systemPrompt, turns) = _completion.Calls[^1];

        Assert.InRange(systemPrompt.Length + turns.Sum(t => t.Content.Length), 18000, 22000);
        Assert.Equal(new string('y', 3000), turns[^2].Content);
        Assert.Contains(new string('b', 6000), systemPrompt);
    }

    [Fact]
    public async Task Ask_WithManySmallAttachments_StillIncludesTheLetter()
    {
        var doc = AddDocument();
        doc.ExtractedText = new string('x', 20000);
        for (var i = 0; i < 20; i++)
            _messages.Items.Add(new ChatMessage
            {
                DocumentId = doc.Id,
                Content = "Hi",
                Attachments = [new ChatAttachment { FileName = new string('n', 255), Text = "short" }]
            });

        await _sut.AskAsync(UserId, doc.Id, new AskRequest("Deadline?"), CancellationToken.None);

        Assert.Contains(new string('x', 6000), LastSystemPrompt);
    }

    [Fact]
    public async Task Ask_LongAttachments_KeepTheNewestWithinTheBudget()
    {
        var doc = AddDocument();
        _vision.ImageText = new string('a', 8000);
        await AskWithAsync(doc, new ChatFile("old.jpg", Jpeg));
        _vision.ImageText = new string('b', 8000);

        await AskWithAsync(doc, new ChatFile("new.jpg", Jpeg));

        Assert.Contains(new string('b', 6000), LastSystemPrompt);
        Assert.DoesNotContain(new string('b', 6001), LastSystemPrompt);
        Assert.Contains(new string('a', 3000), LastSystemPrompt);
        Assert.DoesNotContain(new string('a', 3001), LastSystemPrompt);
        Assert.Contains("text truncated", LastSystemPrompt);
    }

    [Fact]
    public async Task Ask_WhenVisionFails_UsesTheOcrText()
    {
        _vision.Error = new InvalidOperationException("429");

        Assert.True((await AskWithAsync(AddDocument(), new ChatFile("form.jpg", Jpeg))).Success);

        Assert.Contains("OCR text of the photo", LastSystemPrompt);
    }

    [Fact]
    public async Task Ask_WithUnreadablePhoto_SaysSo_AndStoresNothing()
    {
        _vision.Error = new InvalidOperationException("429");
        _ocr.ImageText = " ";

        var outcome = await AskWithAsync(AddDocument(), new ChatFile("form.jpg", Jpeg));

        Assert.Equal(ChatError.Unreadable, outcome.Error);
        Assert.Empty(_completion.Calls);
        Assert.Empty(_storage.Files);
        Assert.Empty(_messages.Items);
    }

    [Fact]
    public async Task Ask_WithPdf_UsesItsTextLayer_OrOcrForScans()
    {
        var doc = AddDocument();
        await AskWithAsync(doc, new ChatFile("form.pdf", Pdf));
        Assert.Contains(_extractor.Result.Text, LastSystemPrompt);

        _extractor.Result = new Docsum.Application.Abstractions.PdfText("", 1);
        await AskWithAsync(doc, new ChatFile("scan.pdf", Pdf));
        Assert.Contains(_ocr.Pages[0], LastSystemPrompt);
    }

    [Fact]
    public async Task Ask_WithInvalidFiles_IsRejectedBeforeAnythingIsRead()
    {
        var doc = AddDocument();
        var photo = new ChatFile("form.jpg", Jpeg);
        var big = new byte[ChatAttachmentReader.MaxImageBytes + 1];
        Jpeg.CopyTo(big, 0);

        ChatOutcome[] outcomes =
        [
            await AskWithAsync(doc, photo, photo, photo, photo),
            await AskWithAsync(doc, new ChatFile("page.svg", "<svg onload=alert(1)>"u8.ToArray())),
            await AskWithAsync(doc, new ChatFile("empty.jpg", [])),
            await AskWithAsync(doc, new ChatFile("big.jpg", big))
        ];

        Assert.All(outcomes, o => Assert.Equal(ChatError.Invalid, o.Error));
        Assert.Null(_vision.ReceivedImageHint);
        Assert.Empty(_storage.Files);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Ask_WhenAnsweringOrSavingFails_LeavesNoFileBehind(bool answerFails)
    {
        if (answerFails) _completion.Error = new InvalidOperationException("503");
        else _messages.Error = new InvalidOperationException("letter deleted meanwhile");

        var error = await Record.ExceptionAsync(() => AskWithAsync(AddDocument(), new ChatFile("form.jpg", Jpeg)));

        Assert.Equal(!answerFails, error is not null);
        Assert.Empty(_storage.Files);
        Assert.Empty(_messages.Items);
    }

    [Fact]
    public async Task OpenAttachment_ChecksOwnerAndLetter()
    {
        var doc = AddDocument();
        var otherLetter = AddDocument();
        var outcome = await AskWithAsync(doc, new ChatFile("form.jpg", Jpeg));
        var id = outcome.Value!.User.Attachments[0].Id;

        Assert.Equal("image/jpeg", (await _sut.OpenAttachmentAsync(UserId, doc.Id, id, CancellationToken.None))!.MediaType);
        Assert.Null(await _sut.OpenAttachmentAsync(OtherUserId, doc.Id, id, CancellationToken.None));
        Assert.Null(await _sut.OpenAttachmentAsync(UserId, otherLetter.Id, id, CancellationToken.None));
    }
}
