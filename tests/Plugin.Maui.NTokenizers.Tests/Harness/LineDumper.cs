using System.Globalization;
using System.Text;
using Plugin.Maui.NTokenizers.Internal;

namespace Plugin.Maui.NTokenizers.Tests.Harness;

// The internal layout model — aliased: Microsoft.Maui.Graphics (globally imported via the
// MAUI packages) has its own LayoutLine/TextSegment types.
using LayoutLine = Plugin.Maui.NTokenizers.Internal.LayoutLine;

/// <summary>
/// The golden format's contract: one record per layout line, fixed pipe-delimited
/// columns —
/// <c>idx | y | height | barDepth | contentX | panId | panWidth | wrapCont | topInset |
/// scale | header | rule | bands | table | markers | firstWord</c>.
/// Floats print as <c>0.###</c> invariant; empty columns print <c>-</c>. This is the
/// diff artifact the goldens gate on — changing the format invalidates every golden.
/// </summary>
internal static class LineDumper
{
    public static string Dump(IReadOnlyList<LayoutLine> lines)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < lines.Count; i++)
        {
            sb.AppendLine(Record(i, lines[i]));
        }
        return sb.ToString();
    }

    private static string Record(int idx, LayoutLine line)
    {
        var header = line.CodeHeader is { } h
            ? $"H[{h.Label ?? ""}]x={F(h.IconX)},y={F(h.IconY)},s={F(h.IconSize)}"
            : "-";
        var rule = line.IsRule ? (line.RuleWidth > 0 ? $"R[{F(line.RuleWidth)}]" : "R[full]") : "-";
        var bands = line.Bands.Count == 0
            ? "-"
            : "B[" + string.Join(",", line.Bands.Select(b => $"x={F(b.X)}:{b.Background.ToHex()}/{b.Accent.ToHex()}")) + "]";
        var table = line.Table is { } t
            ? $"T[w={F(t.Width)},h={F(t.Height)},rows={t.Rows.Count},cols={(t.Rows.Count == 0 ? 0 : t.Rows.Max(r => r.Cells.Count))}]"
            : "-";
        var markers = line.Markers.Count == 0
            ? "-"
            : string.Join(",", line.Markers.Select(m => $"{m.Text}@{F(m.X)}"));

        return string.Join(" | ",
            idx.ToString(CultureInfo.InvariantCulture),
            F(line.Y),
            F(line.Height),
            line.BarDepth.ToString(CultureInfo.InvariantCulture),
            F(line.ContentX),
            line.PanGroupId.ToString(CultureInfo.InvariantCulture),
            F(line.PanIntrinsicWidth),
            line.IsWrapContinuation ? "W" : ".",
            F(line.TopInset),
            F(line.Scale),
            header,
            rule,
            bands,
            table,
            markers,
            FirstWord(line));
    }

    private static string FirstWord(LayoutLine line)
    {
        foreach (var seg in line.Segments)
        {
            if (seg.Icon is { } icon)
            {
                return $"<{icon}>";
            }
            if (!string.IsNullOrWhiteSpace(seg.Text))
            {
                var text = seg.Text.Trim();
                var space = text.IndexOfAny([' ', '\t']);
                return space < 0 ? text : text[..space];
            }
        }
        return "-";
    }

    private static string F(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}