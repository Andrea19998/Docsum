namespace Docsum.Domain;

public enum DocumentStatus { Uploaded, Processing, Done, Failed }

/// <summary>Where <see cref="Document.ExtractedText"/> came from. OCR text may contain recognition errors.</summary>
/// <summary>How the text was obtained. Ocr = Tesseract only; Vision = read by an AI vision model (with Tesseract as a hint).</summary>
public enum TextSource { PdfText, Ocr, Vision }

public class Document
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public int? FolderId { get; set; }
    public Folder? Folder { get; set; }

    public string FileName { get; set; } = string.Empty;
    public string StoredFileName { get; set; } = string.Empty;
    public long SizeBytes { get; set; }

    public string? ExtractedText { get; set; }
    public TextSource TextSource { get; set; } = TextSource.PdfText;

    /// <summary>
    /// A scan that already has OCR text and a summary, waiting for the vision model to replace
    /// them with a better reading. Done in the background so the document is usable right away.
    /// </summary>
    public bool VisionPending { get; set; }
    public string? Summary { get; set; }
    public DocumentStatus Status { get; set; } = DocumentStatus.Uploaded;
    public string? ErrorMessage { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}