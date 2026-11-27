using System.Text;
using Docsum.Application.Abstractions;
using UglyToad.PdfPig;

namespace Docsum.Infrastructure.Processing;

public class PdfPigTextExtractor : IDocumentTextExtractor
{
    public Task<PdfText> ExtractAsync(Stream pdf, CancellationToken ct)
    {
        var sb = new StringBuilder();

        using var document = PdfDocument.Open(pdf);
        foreach (var page in document.GetPages())
        {
            ct.ThrowIfCancellationRequested();
            sb.AppendLine(page.Text);
        }

        // Scanned pages yield no text here; the caller decides whether OCR is needed.
        return Task.FromResult(new PdfText(sb.ToString().Trim(), document.NumberOfPages));
    }
}
