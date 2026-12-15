using System.Text;

namespace Plugin.Maui.NTokenizers.Tests.Harness;

/// <summary>
/// A minimal unified diff (3 lines of context) for golden mismatches — the failure
/// message is the review artifact: what the current pipeline produces versus the
/// expected dump, line by line.
/// </summary>
internal static class UnifiedDiff
{
    private const int Context = 3;

    public static string Create(string expected, string actual, string what)
    {
        var exp = SplitLines(expected);
        var act = SplitLines(actual);

        // LCS lengths (classic DP; the dumps are small).
        var lcs = new int[exp.Length + 1, act.Length + 1];
        for (var i = exp.Length - 1; i >= 0; i--)
        {
            for (var j = act.Length - 1; j >= 0; j--)
            {
                lcs[i, j] = exp[i] == act[j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }
        }

        // Align the two sequences into display lines (unchanged lines included).
        var aligned = new List<(char Kind, string Text)>();
        var x = 0;
        var y = 0;
        while (x < exp.Length && y < act.Length)
        {
            if (exp[x] == act[y])
            {
                aligned.Add((' ', exp[x]));
                x++;
                y++;
            }
            else if (lcs[x + 1, y] >= lcs[x, y + 1])
            {
                aligned.Add(('-', exp[x]));
                x++;
            }
            else
            {
                aligned.Add(('+', act[y]));
                y++;
            }
        }
        while (x < exp.Length)
        {
            aligned.Add(('-', exp[x]));
            x++;
        }
        while (y < act.Length)
        {
            aligned.Add(('+', act[y]));
            y++;
        }

        // Group the changed lines into hunks of Context lines around them
        // (overlapping hunks merge).
        var hunks = new List<(int Start, int End)>();
        for (var i = 0; i < aligned.Count; i++)
        {
            if (aligned[i].Kind == ' ')
            {
                continue;
            }
            var start = Math.Max(0, i - Context);
            var end = Math.Min(aligned.Count, i + Context + 1);
            if (hunks.Count > 0 && start <= hunks[^1].End)
            {
                hunks[^1] = (hunks[^1].Start, Math.Max(hunks[^1].End, end));
            }
            else
            {
                hunks.Add((start, end));
            }
        }

        if (hunks.Count == 0)
        {
            return $"{what}: dumps differ (invisible difference — check line endings)";
        }

        var sb = new StringBuilder();
        sb.AppendLine($"--- expected ({what})");
        sb.AppendLine("+++ actual");
        for (var h = 0; h < hunks.Count; h++)
        {
            if (h > 0)
            {
                sb.AppendLine("...");
            }
            for (var i = hunks[h].Start; i < hunks[h].End; i++)
            {
                sb.Append(aligned[i].Kind == ' ' ? "  " : aligned[i].Kind + " ");
                sb.AppendLine(aligned[i].Text);
            }
        }

        return sb.ToString();
    }

    private static string[] SplitLines(string text) =>
        text.Replace("\r\n", "\n").Split('\n');
}