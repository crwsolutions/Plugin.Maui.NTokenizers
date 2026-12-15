using Plugin.Maui.NTokenizers.Internal;
using Plugin.Maui.NTokenizers.Internal.SharedCore;
using Plugin.Maui.NTokenizers.Tests.Harness;

namespace Plugin.Maui.NTokenizers.Tests;

/// <summary>
/// Batch E — replay determinism (AGENTS.md layout invariants): the op stream is
/// forward-only and a replay is deterministic — two fresh sinks at the same width
/// produce byte-identical dumps (the pan-group ids come from the pass counter, so
/// they are stable), and Reset() + replay reproduces the first dump.
/// </summary>
public class ReplayTests
{
    private static string WideFenceDoc => "```\n" + new string('x', 80) + "\n```\n";

    [Fact]
    public async Task TwoFreshSinksAgreeByteForByte()
    {
        var ops = await MarkdownPipeline.RecordOpsAsync(WideFenceDoc);
        var style = new MarkdownStyle();

        var first = LineDumper.Dump(MarkdownPipeline.Replay(ops, style, MarkdownPipeline.ViewportWidth));
        var second = LineDumper.Dump(MarkdownPipeline.Replay(ops, style, MarkdownPipeline.ViewportWidth));

        Assert.Equal(first, second);
        // The document does pan (the ids are exercised, not vacuous).
        Assert.Contains(MarkdownPipeline.Replay(ops, style, MarkdownPipeline.ViewportWidth), l => l.PanGroupId > 0);
    }

    [Fact]
    public async Task ResetAndReplayReproducesTheFirstDump()
    {
        var ops = await MarkdownPipeline.RecordOpsAsync(WideFenceDoc);
        var style = new MarkdownStyle();

        var sink = new SharedCoreSink(style, FakeMeasure.MeasureDelegate);
        sink.SetWidth(MarkdownPipeline.ViewportWidth);
        foreach (var op in ops)
        {
            SharedCoreOps.Apply(sink, op);
        }
        sink.Flush();
        var first = LineDumper.Dump(sink.Lines);

        sink.Reset();
        sink.SetWidth(MarkdownPipeline.ViewportWidth);
        foreach (var op in ops)
        {
            SharedCoreOps.Apply(sink, op);
        }
        sink.Flush();

        Assert.Equal(first, LineDumper.Dump(sink.Lines));
    }
}