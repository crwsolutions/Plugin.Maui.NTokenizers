using Plugin.Maui.NTokenizers.Internal.SharedCore;
using Plugin.Maui.NTokenizers.Tests.Harness;

namespace Plugin.Maui.NTokenizers.Tests;

/// <summary>
/// Batch C — wrapping & the mid-word break (AGENTS.md layout invariants): prose wraps
/// word-by-word and an over-wide prose word breaks mid-word at the wrap boundary
/// (overflow-wrap: anywhere), never between surrogate halves; pre-formatted content
/// does not break (under pan it does not wrap at all). The golden <c>wrap.md</c>
/// pins the shapes.
/// </summary>
public class WrapTests
{
    [Fact]
    public async Task OverWideProseWordBreaksAtTheBoundary()
    {
        var lines = await MarkdownPipeline.RunAsync("Supercalifragilisticexpialidociousoverlongwordthatcannotfitthescreenevenalone.\n");

        Assert.True(lines.Count > 1);
        Assert.True(lines[1].IsWrapContinuation);
        // The fragments join back into the source word.
        var joined = string.Concat(lines.Select(l => string.Concat(l.Segments.Select(s => s.Text))));
        Assert.StartsWith("Supercalifragilistic", joined);
    }

    [Fact]
    public async Task MidWordBreakNeverSplitsASurrogatePair()
    {
        // One astral-plane emoji per "character": every UTF-16 unit pair is one glyph,
        // and a fragment may only break between code points, never inside a pair.
        var word = string.Concat(Enumerable.Repeat("🚀", 60));
        var lines = await MarkdownPipeline.RunAsync(word + "\n");

        Assert.True(lines.Count > 1);
        foreach (var line in lines)
        {
            foreach (var seg in line.Segments)
            {
                // A fragment ends on a code-point boundary: it may end with a pair's
                // low half, but never with a dangling high half, and never starts
                // with an orphaned low half.
                Assert.False(char.IsHighSurrogate(seg.Text[^1]), "fragment ends mid surrogate pair");
                Assert.False(char.IsLowSurrogate(seg.Text[0]), "fragment starts mid surrogate pair");
            }
        }
    }

    [Fact]
    public async Task PreformattedContentDoesNotBreak()
    {
        // Under the default (pan) handling a fenced code line never wraps: one source
        // line, one laid-out line, no wrap continuation.
        var lines = await MarkdownPipeline.RunAsync("```\n" + new string('x', 200) + "\n```\n");

        var codeLines = lines.Where(l => l.Segments.Count > 0 && !string.IsNullOrEmpty(string.Concat(l.Segments.Select(s => s.Text)))).ToList();
        Assert.All(codeLines, l => Assert.False(l.IsWrapContinuation));
        Assert.DoesNotContain(lines, SeparationTests.IsBlank);
        // The band's single code line carries the whole overflow.
        var code = codeLines.Single(l => l.Bands.Count > 0);
        Assert.True(code.PanIntrinsicWidth > MarkdownPipeline.ViewportWidth);
    }
}

/// <summary>
/// Batch D — pan groups & WrapCode (AGENTS.md layout invariants): a wide block stamps
/// the pan-group facts; the same op list replayed with WrapCode = true stamps no pan
/// facts and wraps at prose granularity; indented code pans; the mechanism stays inert
/// on a narrow document. Goldens: <c>wide-fence.md</c> (pan) and the same input under
/// the wrapcode flag.
/// </summary>
public class PanTests
{
    private static string WideFence => "```\n" + new string('x', 80) + "\n```\n";
    private static string IndentedCode => "    " + new string('y', 80) + "\n";

    [Fact]
    public async Task WideFenceStampsThePanFacts()
    {
        var lines = await MarkdownPipeline.RunAsync(WideFence);

        var code = lines.Single(l => l.Bands.Count > 0 && l.Segments.Count > 0);
        Assert.True(code.PanGroupId > 0);
        // The intrinsic width is the line's extent in view coordinates.
        Assert.True(code.PanIntrinsicWidth > MarkdownPipeline.ViewportWidth);
        Assert.Equal(code.ContentX + 80 * FakeMeasure.MonospaceCharWidth, code.PanIntrinsicWidth);
    }

    [Fact]
    public async Task WrapCodeFlipsTheSameOpsFromPanToWrapping()
    {
        // One recorded op stream, two replays: the flag is a layout-time interpretation.
        var ops = await MarkdownPipeline.RecordOpsAsync(WideFence);
        var style = new MarkdownStyle();
        var panned = MarkdownPipeline.Replay(ops, style, MarkdownPipeline.ViewportWidth);
        style.WrapCode = true;
        var wrapped = MarkdownPipeline.Replay(ops, style, MarkdownPipeline.ViewportWidth);

        Assert.Contains(panned, l => l.PanGroupId > 0);
        Assert.DoesNotContain(wrapped, l => l.PanGroupId > 0);
        // The wrapped replay breaks the wide word and stamps continuations.
        Assert.Contains(wrapped, l => l.IsWrapContinuation);
        Assert.NotEqual(LineDumper.Dump(panned), LineDumper.Dump(wrapped));
    }

    [Fact]
    public async Task IndentedCodePans()
    {
        var lines = await MarkdownPipeline.RunAsync(IndentedCode);

        var code = lines.Single(l => l.Bands.Count > 0 && l.Segments.Count > 0);
        Assert.True(code.PanGroupId > 0);
        Assert.True(code.PanIntrinsicWidth > MarkdownPipeline.ViewportWidth);
    }

    [Fact]
    public async Task PanMechanismIsInertOnANarrowDocument()
    {
        var lines = await MarkdownPipeline.RunAsync("Just some prose.\n");

        Assert.All(lines, l =>
        {
            Assert.Equal(0, l.PanGroupId);
            Assert.Equal(0f, l.PanIntrinsicWidth);
        });
    }
}