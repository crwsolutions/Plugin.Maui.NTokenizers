using Plugin.Maui.NTokenizers.Internal;
using Plugin.Maui.NTokenizers.Internal.SharedCore;
using Plugin.Maui.NTokenizers.Tests.Harness;

namespace Plugin.Maui.NTokenizers.Tests;

/// <summary>
/// Batch F — table streaming (AGENTS.md "Table rendering"): the region grows while it
/// streams (the open region line's Height is refreshed per drain batch), ragged rows
/// pad to the max column count, the alignments stamp the cell lines' X offsets, and a
/// table wider than the viewport at its floors stamps the pan facts. The golden
/// <c>table.md</c> (ragged + aligned) pins the laid-out shapes.
/// </summary>
public class TableTests
{
    private const string RaggedTable = "| a | b |\n|:--|:--|\n| 1 | 2 |\n| 3 |\n";
    private static string WideTable => "| " + new string('w', 60) + " | " + new string('w', 60) + " | " + new string('w', 60) + " |\n|:--|:--|:--|\n| x | y | z |\n";

    [Fact]
    public async Task RegionHeightGrowsPerChunkAndSealsAtClose()
    {
        var ops = await MarkdownPipeline.RecordOpsAsync(RaggedTable);
        var style = new MarkdownStyle();
        var sink = new SharedCoreSink(style, FakeMeasure.MeasureDelegate);
        sink.SetWidth(MarkdownPipeline.ViewportWidth);

        // Drain in batches at the row boundaries (the flush beats), and watch the
        // open region line's height grow per row — then seal at Close.
        var heights = new List<float>();
        var closed = false;
        foreach (var op in ops)
        {
            SharedCoreOps.Apply(sink, op);
            closed |= op.Op == SharedCoreOp.TableEvent && op.TableEventKind == SharedCoreTableEventKind.Close;
            if (op.Op == SharedCoreOp.TableEvent && op.TableEventKind == SharedCoreTableEventKind.Row)
            {
                sink.Flush();
                heights.Add(sink.Lines.Single(l => l.Table is not null).Height);
            }
        }
        sink.Flush();
        var sealedHeight = sink.Lines.Single(l => l.Table is not null).Height;

        Assert.True(closed);
        Assert.True(heights.Count > 1);
        // Strictly growing while rows accumulate...
        for (var i = 1; i < heights.Count; i++)
        {
            Assert.True(heights[i] > heights[i - 1], $"Height did not grow: {heights[i - 1]} -> {heights[i]}");
        }
        // ...and sealed by Close: a further flush changes nothing.
        Assert.Equal(heights[^1], sealedHeight);
    }

    [Fact]
    public async Task RaggedRowsPadToTheMaxColumnCount()
    {
        var lines = await MarkdownPipeline.RunAsync(RaggedTable);
        var table = lines.Single(l => l.Table is not null).Table!;

        var colCount = table.Rows.Max(r => r.Cells.Count);
        Assert.Equal(2, colCount);
        Assert.All(table.Rows, r => Assert.Equal(colCount, r.Cells.Count));
    }

    [Fact]
    public async Task AlignmentsStampTheCellLineOffsets()
    {
        var lines = await MarkdownPipeline.RunAsync("| L | C | R |\n|:--|:--:|--:|\n| a | b | c |\n");
        var table = lines.Single(l => l.Table is not null).Table!;
        var body = table.Rows[1];

        var leftX = body.Cells[0].Lines[0].X;
        var centerX = body.Cells[1].Lines[0].X;
        var rightX = body.Cells[2].Lines[0].X;

        // Content-sized columns: the alignment slack is the cell's own shortfall in
        // its column — the right cell shifts more than the centered one, the left
        // cell keeps the bare padding.
        Assert.True(centerX > leftX);
        Assert.True(rightX > centerX);
    }

    [Fact]
    public async Task WideTableStampsThePanFactsAtItsFloors()
    {
        var lines = await MarkdownPipeline.RunAsync(WideTable);
        var region = lines.Single(l => l.Table is not null);

        Assert.True(region.PanGroupId > 0);
        Assert.True(region.PanIntrinsicWidth > MarkdownPipeline.ViewportWidth);
        Assert.Equal(region.ContentX + region.Table!.Width, region.PanIntrinsicWidth);
    }

}