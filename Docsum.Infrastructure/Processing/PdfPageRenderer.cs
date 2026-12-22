namespace Docsum.Infrastructure.Processing;

public sealed class RenderedPages(DirectoryInfo folder, IReadOnlyList<string> files) : IDisposable
{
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
