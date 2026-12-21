using System.Text.RegularExpressions;

namespace Docsum.Infrastructure.Ai;

public static partial class TranscriptCleanup
{
    [GeneratedRegex(@"([\p{L}\p{N}])\1{11,}")]
    private static partial Regex RunawayRepetition();

    [GeneratedRegex(@"^\s*```[a-zA-Z]*\s*\n|\n\s*```\s*$")]
    private static partial Regex CodeFence();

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
