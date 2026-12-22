using Docsum.Application.Abstractions;
using Docsum.Application.Common;
using Docsum.Application.Documents;

namespace Docsum.Application.Chat;

public record ChatFile(string FileName, byte[] Content);

public record ReadChatFile(string FileName, string MediaType, byte[] Content, string Text);

public class ChatAttachmentReader(IDocumentTextExtractor extractor, IOcrEngine ocr, IVisionReader vision)
{
    public const int MaxImageBytes = 3 * 1024 * 1024;
    public const int MaxPdfBytes = 10 * 1024 * 1024;

    private const string Pdf = "application/pdf";
    private const int MaxStoredChars = 20000;

    public static Result<string> Validate(ChatFile file)
    {
        var name = DisplayName(file.FileName);
        if (file.Content.Length == 0) return Result<string>.Fail($"\"{name}\" is empty.");

        var mediaType = DetectMediaType(file.Content);
        if (mediaType is null)
            return Result<string>.Fail($"\"{name}\" is not supported. Attach a JPG, PNG or WebP photo, or a PDF.");

        var limit = mediaType == Pdf ? MaxPdfBytes : MaxImageBytes;
        return file.Content.Length > limit
            ? Result<string>.Fail($"\"{name}\" is larger than {limit / (1024 * 1024)} MB.")
            : Result<string>.Ok(mediaType);
    }

    public async Task<Result<ReadChatFile>> ReadAsync(ChatFile file, CancellationToken ct)
    {
        var valid = Validate(file);
        if (!valid.Success) return Result<ReadChatFile>.Fail(valid.Error!);

        var mediaType = valid.Value!;
        var text = mediaType == Pdf
            ? await ReadPdfAsync(file.Content, ct)
            : await ReadImageAsync(new ChatImage(file.Content, mediaType), ct);

        var name = DisplayName(file.FileName);
        if (string.IsNullOrWhiteSpace(text))
            return Result<ReadChatFile>.Fail(mediaType == Pdf
                ? $"\"{name}\" could not be read. Try a photo or screenshot of the page instead."
                : $"\"{name}\" could not be read. Try again in a minute, or use a sharper photo.");

        text = text.Trim();
        if (text.Length > MaxStoredChars) text = text[..MaxStoredChars];
        return Result<ReadChatFile>.Ok(new ReadChatFile(name, mediaType, file.Content, text));
    }

    private async Task<string?> ReadPdfAsync(byte[] pdf, CancellationToken ct)
    {
        var text = string.Empty;
        try
        {
            var extracted = await extractor.ExtractAsync(new MemoryStream(pdf), ct);
            text = extracted.Text;
            if (!DocumentProcessor.LooksScanned(extracted)) return text;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
        }

        if (!ocr.IsAvailable) return text;
        try
        {
            var pages = await ocr.RecognizeAsync(new MemoryStream(pdf), ct);
            var recognised = string.Join("\n\n", pages);
            return string.IsNullOrWhiteSpace(recognised) ? text : recognised;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return text;
        }
    }

    private async Task<string?> ReadImageAsync(ChatImage image, CancellationToken ct)
    {
        string? recognised = null;
        if (ocr.IsAvailable)
        {
            try
            {
                recognised = await ocr.RecognizeImageAsync(image, ct);
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
            }
        }

        if (!vision.IsAvailable) return recognised;
        try
        {
            var seen = await vision.ReadImageAsync(image, recognised, ct);
            return string.IsNullOrWhiteSpace(seen) ? recognised : seen;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return recognised;
        }
    }

    private static string? DetectMediaType(ReadOnlySpan<byte> content)
    {
        if (content.StartsWith("%PDF-"u8)) return Pdf;
        if (content.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])) return "image/jpeg";
        if (content.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return "image/png";
        if (content.Length >= 12 && content.StartsWith("RIFF"u8) && content[8..12].SequenceEqual("WEBP"u8))
            return "image/webp";
        return null;
    }

    private static string DisplayName(string fileName)
    {
        var name = new string(Path.GetFileName(fileName).Where(c => !char.IsControl(c) && c != '"').ToArray()).Trim();
        if (name.Length == 0) return "file";
        return name.Length > 255 ? name[..255] : name;
    }
}
