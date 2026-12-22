namespace Docsum.Infrastructure.Processing;

public class OcrOptions
{
    public const string SectionName = "Ocr";

    public bool Enabled { get; set; } = true;
    public string Languages { get; set; } = "deu+eng";

    public string TesseractPath { get; set; } = "tesseract";
    public string PdftoppmPath { get; set; } = "pdftoppm";
    public int Dpi { get; set; } = 300;

    public int MaxPages { get; set; } = 20;

    public int PageTimeoutSeconds { get; set; } = 120;
}
