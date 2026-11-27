namespace Docsum.Infrastructure.Processing;

public class OcrOptions
{
    public const string SectionName = "Ocr";

    public bool Enabled { get; set; } = true;

    /// <summary>Tesseract language codes joined with '+'. "deu" needs tesseract-langpack-deu / tesseract-ocr-deu.</summary>
    public string Languages { get; set; } = "deu+eng";

    public string TesseractPath { get; set; } = "tesseract";

    /// <summary>From poppler-utils; renders PDF pages to images for Tesseract.</summary>
    public string PdftoppmPath { get; set; } = "pdftoppm";

    /// <summary>300 dpi is Tesseract's sweet spot for letters.</summary>
    public int Dpi { get; set; } = 300;

    public int MaxPages { get; set; } = 20;

    public int PageTimeoutSeconds { get; set; } = 120;
}
