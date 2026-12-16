namespace Docsum.Infrastructure.Processing;

/// <summary>Page images in a temporary folder; disposing deletes the folder.</summary>
public sealed class RenderedPages(DirectoryInfo folder, IReadOnlyList<string> files) : IDisposable
{
    /// <summary>Grayscale PNG files, in page order.</summary>
    public IReadOnlyList<string> Files { get; } = files;

    public void Dispose()
    {
        try
        {
            folder.Delete(recursive: true);
        }
        catch (IOException)
        {
            // Best effort: the OS cleans its temp folder eventually.
        }
    }
}

/// <summary>Renders PDF pages to images with poppler's pdftoppm (for OCR and vision models).</summary>
public static class PdfPageRenderer
{
    public static async Task<RenderedPages> RenderAsync(
        Stream pdf, string pdftoppmPath, int dpi, int maxPages, TimeSpan timeout, CancellationToken ct)
    {
        var folder = Directory.CreateTempSubdirectory("docsum-pages-");
        try
        {
            var input = Path.Combine(folder.FullName, "input.pdf");
            await using (var file = File.Create(input))
                await pdf.CopyToAsync(file, ct);

            await ProcessRunner.RunAsync(pdftoppmPath,
                ["-r", dpi.ToString(), "-gray", "-png", "-l", maxPages.ToString(),
                    input, Path.Combine(folder.FullName, "page")],
                timeout, ct);

            // pdftoppm zero-pads page numbers (page-01.png ...), so ordinal order is page order.
            var files = folder.GetFiles("page-*.png")
                .OrderBy(f => f.Name, StringComparer.Ordinal)
                .Select(f => f.FullName)
                .ToList();
            if (files.Count == 0)
                throw new InvalidOperationException("pdftoppm produced no page images.");

            return new RenderedPages(folder, files);
        }
        catch
        {
            new RenderedPages(folder, []).Dispose();
            throw;
        }
    }
}
