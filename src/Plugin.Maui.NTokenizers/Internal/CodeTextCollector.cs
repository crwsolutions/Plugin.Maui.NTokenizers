using System.Text;

namespace Plugin.Maui.NTokenizers.Internal;

/// <summary>
/// The copy collector: the source text of the code band run below a stamped code
/// header, joined as source lines — a wrap continuation (the sink split a run that
/// no longer fit) joins without a newline. Extracted from <c>MarkdownView</c> so
/// the tests compare the collected text with the fence's source; the view keeps
/// the hit-test, the clipboard call and the empty-text guard.
/// </summary>
internal static class CodeTextCollector
{
    internal static string Collect(IReadOnlyList<LayoutLine> lines, int headerIndex)
    {
        var sb = new StringBuilder();
        for (var j = headerIndex + 1; j < lines.Count && lines[j].Bands.Count > 0; j++)
        {
            if (sb.Length > 0 && !lines[j].IsWrapContinuation)
            {
                sb.Append('\n');
            }
            foreach (var seg in lines[j].Segments)
            {
                sb.Append(seg.Text);
            }
        }

        return sb.ToString();
    }
}