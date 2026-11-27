using Docsum.Application.Abstractions;
using Docsum.Application.Documents;
using Docsum.Application.Tests.Fakes;
using Docsum.Domain;

namespace Docsum.Application.Tests.Documents;

public class DocumentProcessorTests
{
    private readonly FakeFileStorage _storage = new();
    private readonly FakeTextExtractor _extractor = new();
    private readonly FakeOcrEngine _ocr = new();
    private readonly FakeDocumentSummarizer _summarizer = new();
    private readonly DocumentProcessor _sut;

    private const string StoredName = "stored.pdf";

    public DocumentProcessorTests()
    {
        _sut = new DocumentProcessor(_storage, _extractor, _ocr, _summarizer);
        _storage.Files[StoredName] = "%PDF-1.7 fake"u8.ToArray();
    }

    private static Document NewDocument() => new()
    {
        Id = 1, UserId = 1, FileName = "letter.pdf", StoredFileName = StoredName,
        Status = DocumentStatus.Processing
    };

    private void ScannedPdf(int pages = 4, string text = "") => _extractor.Result = new PdfText(text, pages);

    [Fact]
    public async Task TextPdf_IsDone_WithoutOcr()
    {
        var doc = NewDocument();

        var report = await _sut.ProcessAsync(doc, CancellationToken.None);

        Assert.Equal(DocumentStatus.Done, report.Status);
        Assert.Equal(DocumentStatus.Done, doc.Status);
        Assert.Equal(TextSource.PdfText, doc.TextSource);
        Assert.Equal(_extractor.Result.Text, doc.ExtractedText);
        Assert.Equal(_summarizer.Summary, doc.Summary);
        Assert.Equal(0, _ocr.Calls);
    }

    [Fact]
    public async Task ScannedPdf_UsesOcrText_AndSummarizesIt()
    {
        ScannedPdf();
        var doc = NewDocument();

        var report = await _sut.ProcessAsync(doc, CancellationToken.None);

        Assert.Equal(DocumentStatus.Done, report.Status);
        Assert.Equal(TextSource.Ocr, doc.TextSource);
        Assert.Equal(_ocr.Text, doc.ExtractedText);
        Assert.Equal(_ocr.Text, Assert.Single(_summarizer.Calls));
        Assert.Null(doc.ErrorMessage);
    }

    [Fact]
    public async Task ScanWithTinyTextLayer_StillUsesOcr()
    {
        // e.g. only page numbers: far below the per-page threshold
        ScannedPdf(pages: 2, text: "Seite 1\nSeite 2");
        var doc = NewDocument();

        await _sut.ProcessAsync(doc, CancellationToken.None);

        Assert.Equal(1, _ocr.Calls);
        Assert.Equal(TextSource.Ocr, doc.TextSource);
    }

    [Fact]
    public async Task ScannedPdf_WithoutOcr_FailsWithClearMessage()
    {
        ScannedPdf();
        _ocr.IsAvailable = false;
        var doc = NewDocument();

        var report = await _sut.ProcessAsync(doc, CancellationToken.None);

        Assert.Equal(DocumentStatus.Failed, report.Status);
        Assert.Equal(DocumentProcessor.OcrUnavailableMessage, doc.ErrorMessage);
        Assert.Null(doc.ExtractedText);
        Assert.Empty(_summarizer.Calls);
    }

    [Fact]
    public async Task ScannedPdf_OcrFindsNothing_Fails()
    {
        ScannedPdf();
        _ocr.Text = "  \n\n ";
        var doc = NewDocument();

        await _sut.ProcessAsync(doc, CancellationToken.None);

        Assert.Equal(DocumentStatus.Failed, doc.Status);
        Assert.Equal(DocumentProcessor.NoTextFoundMessage, doc.ErrorMessage);
        Assert.Empty(_summarizer.Calls);
    }

    [Fact]
    public async Task ScannedPdf_OcrCrashes_FailsAndReportsError()
    {
        ScannedPdf();
        _ocr.Error = new InvalidOperationException("tesseract exited with code 1");
        var doc = NewDocument();

        var report = await _sut.ProcessAsync(doc, CancellationToken.None);

        Assert.Equal(DocumentStatus.Failed, doc.Status);
        Assert.Equal(DocumentProcessor.OcrFailedMessage, doc.ErrorMessage);
        Assert.Same(_ocr.Error, report.Error);
    }

    [Fact]
    public async Task UnreadablePdf_Fails()
    {
        _extractor.Error = new FormatException("bad xref");
        var doc = NewDocument();

        var report = await _sut.ProcessAsync(doc, CancellationToken.None);

        Assert.Equal(DocumentStatus.Failed, doc.Status);
        Assert.Equal(DocumentProcessor.UnreadableMessage, doc.ErrorMessage);
        Assert.Same(_extractor.Error, report.Error);
        Assert.Equal(0, _ocr.Calls);
    }

    [Fact]
    public async Task MissingFile_Fails()
    {
        _storage.Files.Clear();
        var doc = NewDocument();

        await _sut.ProcessAsync(doc, CancellationToken.None);

        Assert.Equal(DocumentStatus.Failed, doc.Status);
        Assert.Equal(DocumentProcessor.MissingFileMessage, doc.ErrorMessage);
    }

    [Fact]
    public async Task SummaryFailure_KeepsDocumentDone()
    {
        _summarizer.Error = new HttpRequestException("429");
        var doc = NewDocument();

        var report = await _sut.ProcessAsync(doc, CancellationToken.None);

        Assert.Equal(DocumentStatus.Done, doc.Status);
        Assert.NotNull(doc.ExtractedText);
        Assert.Null(doc.Summary);
        Assert.Same(_summarizer.Error, report.SummaryError);
    }

    [Fact]
    public async Task Cancellation_Propagates()
    {
        ScannedPdf();
        _ocr.Error = new OperationCanceledException();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _sut.ProcessAsync(NewDocument(), CancellationToken.None));
    }

    [Theory]
    [InlineData("", 1, true)]
    [InlineData("Seite 1", 1, true)]
    [InlineData("Sehr geehrte Damen und Herren, anbei Ihr Bescheid.", 1, false)]
    [InlineData("Sehr geehrte Damen und Herren, anbei Ihr Bescheid.", 4, true)]
    [InlineData("", 0, true)]
    public void LooksScanned_UsesCharsPerPage(string text, int pages, bool expected) =>
        Assert.Equal(expected, DocumentProcessor.LooksScanned(new PdfText(text, pages)));
}
