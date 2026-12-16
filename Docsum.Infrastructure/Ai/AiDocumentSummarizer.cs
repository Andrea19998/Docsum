using Docsum.Application.Abstractions;
using Docsum.Domain;

namespace Docsum.Infrastructure.Ai;

public class AiDocumentSummarizer(IChatCompletion chat) : IDocumentSummarizer
{
    private const int MaxChars = 15000;

    private const string BasePrompt =
        "You summarize German bureaucratic letters for a private person who is not a lawyer. " +
        "Write a short plain-language summary in English covering: (1) what this letter is, " +
        "(2) what action the recipient must take, if any, (3) any deadline, amount to pay, or " +
        "documents to send. Use at most 5 short bullet points. Do not invent facts that are not " +
        "in the letter. Do not give legal advice.";

    private const string ScanPrompt =
        "\n\nThe text was recognised from a scanned image, so it may contain recognition errors. " +
        "Ignore garbled fragments from logos, stamps and barcodes. Treat a checkbox as ticked only " +
        "when it is written as [x]; an empty [ ] is not an answer. If a deadline, amount or reference " +
        "number looks garbled or appears in inconsistent versions, tell the reader to check it in the " +
        "original letter instead of stating it with confidence. Write for the letter's recipient: never " +
        "mention OCR, scanning, text recognition or \"the text\"; refer only to the letter itself.";

    public bool IsConfigured => chat.IsConfigured;

    public async Task<string?> SummarizeAsync(string text, TextSource source, CancellationToken ct)
    {
        if (!chat.IsConfigured || string.IsNullOrWhiteSpace(text)) return null;

        var truncated = text.Length <= MaxChars ? text : text[..MaxChars];
        var system = source == TextSource.PdfText ? BasePrompt : BasePrompt + ScanPrompt;

        var answer = await chat.CompleteAsync(system, [new ChatTurn("user", truncated)], ct);

        return string.IsNullOrWhiteSpace(answer) ? null : answer.Trim();
    }
}
