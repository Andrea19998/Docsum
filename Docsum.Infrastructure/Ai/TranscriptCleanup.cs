using System.Text.RegularExpressions;

namespace Docsum.Infrastructure.Ai;

/// <summary>Repairs typical vision-model output defects before the text is stored.</summary>
public static partial class TranscriptCleanup
{
    /// <summary>
    /// The same letter or digit 12+ times in a row. Real letters never contain that, but vision
    /// models loop on machine-readable code strips ("0351000000000000…") until the output limit.
    /// </summary>
    [GeneratedRegex(@"([\p{L}\p{N}])\1{11,}")]
    private static partial Regex RunawayRepetition();

    [GeneratedRegex(@"^\s*```[a-zA-Z]*\s*\n|\n\s*```\s*$")]
    private static partial Regex CodeFence();

    /// <summary>Cuts each runaway repetition off at its start and marks the rest unreadable.</summary>
    public static string Clean(string text, out bool removedRepetition)
    {
        var found = false;
        var lines = CodeFence().Replace(text.Trim(), string.Empty).Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var match = RunawayRepetition().Match(lines[i]);
            if (!match.Success) continue;

            found = true;
            var kept = lines[i][..match.Index].TrimEnd();
            lines[i] = kept.Length > 0 ? $"{kept} [unreadable]" : "[unreadable]";
        }

        removedRepetition = found;
        return string.Join('\n', lines).Trim();
    }
}
