using System.Text;
using NTokenizers.Markdown;
using Plugin.Maui.NTokenizers.Internal;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers.Tests.Harness;

// The internal layout model — aliased: Microsoft.Maui.Graphics (globally imported via the
// MAUI packages) has its own LayoutLine/TextSegment types.
using LayoutLine = Plugin.Maui.NTokenizers.Internal.LayoutLine;

/// <summary>
/// The pipeline entry point: markdown text through the real tokenizer, the real
/// <see cref="SharedCoreContext"/> (with its block recipes) into an op list, then the
/// ops replayed through the shared production dispatch (<see cref="SharedCoreOps.Apply"/>)
/// into a fresh <see cref="SharedCoreSink"/> with the fake measure. No canvas, fonts,
/// device or dispatcher.
/// </summary>
internal static class MarkdownPipeline
{
    /// <summary>The harness viewport width (DIP): phone-like — wide enough for prose wraps, narrow enough that pan tests overflow.</summary>
    public const float ViewportWidth = 360f;

    /// <summary>
    /// Parses the markdown and replays the recorded ops into a fresh sink at the given
    /// width: the layout lines of the document, headless, UTF-8.
    /// </summary>
    public static async Task<IReadOnlyList<LayoutLine>> RunAsync(
        string markdown, MarkdownStyle? style = null, float width = ViewportWidth, bool wrapCode = false,
        ImageStore? images = null)
    {
        style ??= new MarkdownStyle();
        if (wrapCode)
        {
            style.WrapCode = true;
        }

        var ops = await RecordOpsAsync(markdown, style);
        return Replay(ops, style, width, images);
    }

    /// <summary>Parses the markdown into its recorded op stream (the queue's stand-in).</summary>
    public static async Task<IReadOnlyList<SharedCoreWriteOp>> RecordOpsAsync(string markdown, MarkdownStyle? style = null)
    {
        style ??= new MarkdownStyle();
        var recorder = new OpRecorder();
        var context = new SharedCoreContext(recorder, style);
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(markdown));
        var tokenizer = MarkdownTokenizer.Create();
        await tokenizer.ParseAndReturnSourceAsync(stream, Encoding.UTF8, CancellationToken.None, context.WriteTokenAsync);
        return recorder.Ops;
    }

    /// <summary>Replays a recorded op stream into a fresh sink at the given width (one drain batch + flush).</summary>
    public static IReadOnlyList<LayoutLine> Replay(IReadOnlyList<SharedCoreWriteOp> ops, MarkdownStyle style, float width, ImageStore? images = null)
    {
        var sink = new SharedCoreSink(style, FakeMeasure.MeasureDelegate, images);
        sink.SetWidth(width);
        foreach (var op in ops)
        {
            SharedCoreOps.Apply(sink, op);
        }
        // The region family's deferred layout: the replay ends with one flush, like a drain batch.
        sink.Flush();
        return sink.Lines;
    }
}