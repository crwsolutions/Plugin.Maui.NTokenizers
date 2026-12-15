using Plugin.Maui.NTokenizers.Tests.Harness;

namespace Plugin.Maui.NTokenizers.Tests;

/// <summary>
/// Harness self-check (plan step 4): the pipeline dumps a two-paragraph document and
/// the dump is stable across runs — the golden gate's premise.
/// </summary>
public class PipelineTests
{
    private const string TwoParagraphs = "First paragraph.\n\nSecond paragraph.\n";

    [Fact]
    public async Task DumpIsStableAcrossRuns()
    {
        var first = LineDumper.Dump(await MarkdownPipeline.RunAsync(TwoParagraphs));
        var second = LineDumper.Dump(await MarkdownPipeline.RunAsync(TwoParagraphs));

        Assert.Equal(first, second);
        Assert.False(string.IsNullOrWhiteSpace(first));
    }

    [Fact]
    public async Task TwoParagraphsSeparateWithOneBlankLine()
    {
        // The separation contract: a block after a closed paragraph is preceded by
        // exactly one blank line — three lines for two paragraphs.
        var lines = await MarkdownPipeline.RunAsync(TwoParagraphs);

        Assert.Equal(3, lines.Count);
        Assert.Equal("First", lines[0].Segments[0].Text.Split(' ')[0]);
        Assert.Empty(lines[1].Segments);
        Assert.Equal("Second", lines[2].Segments[0].Text.Split(' ')[0]);
    }
}