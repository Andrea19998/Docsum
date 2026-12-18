using Docsum.Application.Abstractions;
using Docsum.Application.Documents;
using Docsum.Application.UnitTests.Fakes;
using Docsum.Domain;

namespace Docsum.Application.UnitTests.Documents;

public class DocumentProcessorTests
{
    private readonly FakeFileStorage _storage = new();
    private readonly FakeTextExtractor _extractor = new();
    private readonly FakeOcrEngine _ocr = new();
    private readonly FakeVisionReader _vision = new();
    private readonly FakeDocumentSummarizer _summarizer = new();
    private readonly DocumentProcessor _sut;

    private const string StoredName = "stored.pdf";

    public DocumentProcessorTests()
    {
        _sut = new DocumentProcessor(_storage, _extractor, _ocr, _vision, _summarizer);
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

    // ---- Vision: first pass (OCR now, vision later) ----

    [Fact]
    public async Task Scan_WithVision_FinishesWithOcrNowAndMarksVisionPending()
    {
        ScannedPdf();
        _vision.IsAvailable = true;
        var doc = NewDocument();

        var report = await _sut.ProcessAsync(doc, CancellationToken.None);

        Assert.Equal(DocumentStatus.Done, report.Status);
        Assert.Equal(TextSource.Ocr, doc.TextSource);
        Assert.Equal(_ocr.Text, doc.ExtractedText);
        Assert.True(doc.VisionPending);
        Assert.Equal(0, _vision.Calls);                       // no waiting during the first pass
        Assert.Equal(TextSource.Ocr, Assert.Single(_summarizer.Sources));
    }

    [Fact]
    public async Task Scan_WithoutVision_IsNotPending()
    {
        ScannedPdf();
        var doc = NewDocument();

        await _sut.ProcessAsync(doc, CancellationToken.None);

        Assert.Equal(TextSource.Ocr, doc.TextSource);
        Assert.False(doc.VisionPending);
    }

    [Fact]
    public async Task Scan_WhenOcrFindsNothing_VisionReadsItImmediately()
    {
        ScannedPdf();
        _ocr.Text = "  \n ";
        _vision.IsAvailable = true;
        var doc = NewDocument();

        await _sut.ProcessAsync(doc, CancellationToken.None);

        Assert.Equal(DocumentStatus.Done, doc.Status);
        Assert.Equal(TextSource.Vision, doc.TextSource);
        Assert.Equal(_vision.Pages[0], doc.ExtractedText);
        Assert.False(doc.VisionPending);
    }

    [Fact]
    public async Task Scan_WithoutTesseract_VisionReadsItImmediatelyWithoutHints()
    {
        ScannedPdf();
        _ocr.IsAvailable = false;
        _vision.IsAvailable = true;
        var doc = NewDocument();

        await _sut.ProcessAsync(doc, CancellationToken.None);

        Assert.Equal(TextSource.Vision, doc.TextSource);
        Assert.Equal(0, _ocr.Calls);
        Assert.Empty(_vision.ReceivedOcrPages!);
        Assert.False(doc.VisionPending);
    }

    [Fact]
    public async Task Scan_WhenTesseractCrashes_VisionStillReadsIt()
    {
        ScannedPdf();
        _ocr.Error = new InvalidOperationException("tesseract exited with code 1");
        _vision.IsAvailable = true;
        var doc = NewDocument();

        var report = await _sut.ProcessAsync(doc, CancellationToken.None);

        Assert.Equal(DocumentStatus.Done, report.Status);
        Assert.Equal(TextSource.Vision, doc.TextSource);
    }

    [Fact]
    public async Task Scan_WhenBothFail_FailsWithOcrMessageAndReportsBoth()
    {
        ScannedPdf();
        _ocr.Error = new InvalidOperationException("tesseract exited with code 1");
        _vision.IsAvailable = true;
        _vision.Error = new InvalidOperationException("401");
        var doc = NewDocument();

        var report = await _sut.ProcessAsync(doc, CancellationToken.None);

        Assert.Equal(DocumentStatus.Failed, doc.Status);
        Assert.Equal(DocumentProcessor.OcrFailedMessage, doc.ErrorMessage);
        Assert.Same(_ocr.Error, report.Error);
        Assert.Same(_vision.Error, report.VisionError);
        Assert.False(doc.VisionPending);
    }

    [Fact]
    public async Task TextPdf_NeverUsesVision()
    {
        _vision.IsAvailable = true;
        var doc = NewDocument();
        doc.VisionPending = true;                              // e.g. left over from a reprocessed scan

        await _sut.ProcessAsync(doc, CancellationToken.None);

        Assert.Equal(TextSource.PdfText, doc.TextSource);
        Assert.False(doc.VisionPending);
        Assert.Equal(0, _vision.Calls);
    }

    // ---- Vision: background upgrade ----

    private Document OcrDocumentAwaitingVision()
    {
        var doc = NewDocument();
        doc.Status = DocumentStatus.Done;
        doc.TextSource = TextSource.Ocr;
        doc.ExtractedText = "Finanzamt Berlln. Nachzahlung: 26O EUR";
        doc.Summary = "- OCR-based summary";
        doc.VisionPending = true;
        _vision.IsAvailable = true;
        _summarizer.Summary = "- Vision-based summary";
        return doc;
    }

    [Fact]
    public async Task Upgrade_ReplacesTextAndSummary_SendingOcrPagesAsHints()
    {
        var doc = OcrDocumentAwaitingVision();

        var report = await _sut.UpgradeWithVisionAsync(doc, CancellationToken.None);

        Assert.True(report.Upgraded);
        Assert.Equal(TextSource.Vision, doc.TextSource);
        Assert.Equal(_vision.Pages[0], doc.ExtractedText);
        Assert.Equal("- Vision-based summary", doc.Summary);
        Assert.False(doc.VisionPending);
        Assert.Equal(_ocr.Pages, _vision.ReceivedOcrPages);
        Assert.Equal(TextSource.Vision, Assert.Single(_summarizer.Sources));
    }

    [Fact]
    public async Task Upgrade_PagesVisionCouldNotRead_KeepTheirOcrText()
    {
        var doc = OcrDocumentAwaitingVision();
        _ocr.Pages = ["ocr page 1", "ocr page 2", "ocr page 3"];
        _vision.Pages = ["vision page 1", null];               // page 2 cut short, page 3 beyond its page limit

        await _sut.UpgradeWithVisionAsync(doc, CancellationToken.None);

        Assert.Equal("vision page 1\n\nocr page 2\n\nocr page 3", doc.ExtractedText);
    }

    [Fact]
    public async Task Upgrade_WhenVisionFails_KeepsOcrTextAndSummary_AndClearsFlag()
    {
        var doc = OcrDocumentAwaitingVision();
        _vision.Error = new InvalidOperationException("429 rate limited");

        var report = await _sut.UpgradeWithVisionAsync(doc, CancellationToken.None);

        Assert.False(report.Upgraded);
        Assert.Same(_vision.Error, report.VisionError);
        Assert.Equal(TextSource.Ocr, doc.TextSource);
        Assert.Equal("Finanzamt Berlln. Nachzahlung: 26O EUR", doc.ExtractedText);
        Assert.Equal("- OCR-based summary", doc.Summary);
        Assert.False(doc.VisionPending);                       // not retried forever
    }

    [Fact]
    public async Task Upgrade_WhenVisionReadsNothing_KeepsOcrText()
    {
        var doc = OcrDocumentAwaitingVision();
        _vision.Pages = [null];

        var report = await _sut.UpgradeWithVisionAsync(doc, CancellationToken.None);

        Assert.False(report.Upgraded);
        Assert.Equal(TextSource.Ocr, doc.TextSource);
        Assert.Empty(_summarizer.Sources);
    }

    [Fact]
    public async Task Upgrade_WhenNewSummaryFails_KeepsTheOldSummary()
    {
        var doc = OcrDocumentAwaitingVision();
        _summarizer.Error = new HttpRequestException("429");

        var report = await _sut.UpgradeWithVisionAsync(doc, CancellationToken.None);

        Assert.True(report.Upgraded);
        Assert.Same(_summarizer.Error, report.SummaryError);
        Assert.Equal(TextSource.Vision, doc.TextSource);
        Assert.Equal("- OCR-based summary", doc.Summary);
    }

    [Fact]
    public async Task Upgrade_WhenVisionWasSwitchedOff_JustClearsFlag()
    {
        var doc = OcrDocumentAwaitingVision();
        _vision.IsAvailable = false;

        var report = await _sut.UpgradeWithVisionAsync(doc, CancellationToken.None);

        Assert.False(report.Upgraded);
        Assert.False(doc.VisionPending);
        Assert.Equal(0, _vision.Calls);
    }

    [Fact]
    public async Task Upgrade_Cancellation_Propagates()
    {
        var doc = OcrDocumentAwaitingVision();
        _vision.Error = new OperationCanceledException();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _sut.UpgradeWithVisionAsync(doc, CancellationToken.None));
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
