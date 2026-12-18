using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Docsum.IntegrationTests.Infrastructure;

public static class TestPdf
{
    /// <summary>A one-page PDF with a real text layer, so it is processed without OCR.</summary>
    public static byte[] WithText(string text = "Finanzamt Berlin: Please pay the tax arrears of 260 EUR by 15 January.")
    {
        var builder = new PdfDocumentBuilder();
        var page = builder.AddPage(PageSize.A4);
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        page.AddText(text, 11, new PdfPoint(40, 760), font);
        return builder.Build();
    }
}
