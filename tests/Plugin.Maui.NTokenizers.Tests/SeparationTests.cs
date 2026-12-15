using Plugin.Maui.NTokenizers.Internal;
using Plugin.Maui.NTokenizers.Tests.Harness;

namespace Plugin.Maui.NTokenizers.Tests;

using LayoutLine = Plugin.Maui.NTokenizers.Internal.LayoutLine;

/// <summary>
/// Batch A — the separation contract (AGENTS.md layout invariants): exactly one blank
/// line between blocks, the trailing newline adds none, whitespace-only Text never
/// emits, and '\r\n' normalizes. The golden <c>separation.md</c> pins the shapes;
/// these assertions explain the invariants structurally.
/// </summary>
public class SeparationTests
{
    [Fact]
    public async Task TrailingNewlineAddsNoBlankLine()
    {
        var withNewline = await MarkdownPipeline.RunAsync("One line.");
        var withTwoNewlines = await MarkdownPipeline.RunAsync("One line.\n");
        var withBlankTail = await MarkdownPipeline.RunAsync("One line.\n\n\n");

        Assert.Single(withNewline);
        Assert.Equal(LineDumper.Dump(withNewline), LineDumper.Dump(withTwoNewlines));
        Assert.Equal(LineDumper.Dump(withNewline), LineDumper.Dump(withBlankTail));
    }

    [Fact]
    public async Task ExactlyOneBlankLineBetweenBlocks()
    {
        var lines = await MarkdownPipeline.RunAsync("Para one.\n\n## Head\n\nPara two.\n");

        // Paragraph, blank, heading, paragraph — the heading's sub-document context
        // drops its paragraph separation, so no blank line follows the heading
        // (AGENTS.md: the horizontal rule after a heading follows directly, same reason).
        Assert.Equal(4, lines.Count);
        Assert.True(IsBlank(lines[1]));
        Assert.False(IsBlank(lines[2]));
        Assert.Equal("Para", lines[0].Segments[0].Text.Split(' ')[0]);
        Assert.Equal("Head", FirstWord(lines[2]));
        Assert.Equal("Para", FirstWord(lines[3]));
    }

    [Fact]
    public async Task WhitespaceOnlyTextNeverEmitsALine()
    {
        // CRLF endings normalize to '\n'; the separator whitespace between blocks is
        // consumed everywhere and never opens a line of its own.
        var crlf = await MarkdownPipeline.RunAsync("a\r\n\r\nb\r\n");
        var lf = await MarkdownPipeline.RunAsync("a\n\nb\n");

        Assert.Equal(3, crlf.Count);
        Assert.Equal(LineDumper.Dump(lf), LineDumper.Dump(crlf));
        Assert.True(IsBlank(crlf[1]));
    }

    [Fact]
    public async Task NoBlankLineAtDocumentEnd()
    {
        var lines = await MarkdownPipeline.RunAsync("Para.\n");

        Assert.False(IsBlank(lines[^1]));
    }

    /// <summary>A separation line carries only the left side: no segments, no marker, no band.</summary>
    internal static bool IsBlank(LayoutLine line) =>
        line.Segments.Count == 0 && line.Markers.Count == 0 && line.Bands.Count == 0 &&
        line.CodeHeader is null && line.Table is null && !line.IsRule;

    internal static string FirstWord(LayoutLine line)
    {
        foreach (var seg in line.Segments)
        {
            if (!string.IsNullOrWhiteSpace(seg.Text))
            {
                var text = seg.Text.Trim();
                var space = text.IndexOf(' ');
                return space < 0 ? text : text[..space];
            }
        }
        return "";
    }
}