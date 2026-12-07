using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using NTokenizers.Markdown.Metadata;

namespace Plugin.Maui.NTokenizers.Internal.SharedCore;

/// <summary>
/// The MAUI backend of <see cref="ISharedCoreWriter"/>: the parse thread appends write
/// operations under a lock; at most one main-thread drain is scheduled per batch (the
/// coalesced-notify pattern), so the tokenizer throttles itself to the UI thread exactly
/// like the console throttles to the ANSI cursor. The drained operations are applied
/// forward-only into the <see cref="SharedCoreSink"/> by the view.
/// </summary>
internal sealed class SharedCoreOpQueue : ISharedCoreWriter
{
    private readonly object gate = new();
    private readonly List<SharedCoreWriteOp> pending = new();
    private readonly IDispatcher dispatcher;
    private readonly Action drainCallback;
    private bool notifyScheduled;

    /// <param name="dispatcher">The UI dispatcher the drain runs on.</param>
    /// <param name="drainCallback">
    /// Called on the main thread when a batch of operations is ready; it must call
    /// <see cref="Drain"/> and apply the result.
    /// </param>
    internal SharedCoreOpQueue(IDispatcher dispatcher, Action drainCallback)
    {
        this.dispatcher = dispatcher;
        this.drainCallback = drainCallback;
    }

    public void PushFrame(FrameSpec spec) => Enqueue(new SharedCoreWriteOp(SharedCoreOp.PushFrame, string.Empty, FontStyleType.Normal, 0, Colors.Black, false, Frame: spec));

    public void PopFrame() => Enqueue(new SharedCoreWriteOp(SharedCoreOp.PopFrame, string.Empty, FontStyleType.Normal, 0, Colors.Black, false));

    public void Write(string text, FontStyleType fontStyle, int weight, Color color, bool monospace, SharedCoreDecoration decoration, string? href = null) =>
        Enqueue(new SharedCoreWriteOp(SharedCoreOp.Write, text, fontStyle, weight, color, monospace, decoration, href));

    public void WriteIcon(InlineIconKind icon, Color color, string? href = null) =>
        Enqueue(new SharedCoreWriteOp(SharedCoreOp.WriteIcon, string.Empty, FontStyleType.Normal, 0, color, false, Href: href, Icon: icon));

    public void WriteCodeHeader(string label = "") =>
        Enqueue(new SharedCoreWriteOp(SharedCoreOp.WriteCodeHeader, label, FontStyleType.Normal, 0, Colors.Black, false));

    public void TableEvent(SharedCoreTableEventKind kind, IReadOnlyList<Justify>? alignments = null) =>
        Enqueue(new SharedCoreWriteOp(SharedCoreOp.TableEvent, string.Empty, FontStyleType.Normal, 0, Colors.Black, false, TableEventKind: kind, Alignments: alignments));

    public void EnsureNewLine() => Enqueue(new SharedCoreWriteOp(SharedCoreOp.EnsureNewLine, string.Empty, FontStyleType.Normal, 0, Colors.Black, false));

    public void BlankLine() => Enqueue(new SharedCoreWriteOp(SharedCoreOp.BlankLine, string.Empty, FontStyleType.Normal, 0, Colors.Black, false));

    public void HorizontalRule(float maxWidth = 0f) => Enqueue(new SharedCoreWriteOp(SharedCoreOp.HorizontalRule, string.Empty, FontStyleType.Normal, 0, Colors.Black, false, RuleMaxWidth: maxWidth));

    public void FinishLine() => Enqueue(new SharedCoreWriteOp(SharedCoreOp.FinishLine, string.Empty, FontStyleType.Normal, 0, Colors.Black, false));

    private void Enqueue(SharedCoreWriteOp op)
    {
        lock (gate)
        {
            pending.Add(op);
        }
        ScheduleNotify();
    }

    /// <summary>Schedules at most one main-thread drain per batch (coalesced notify).</summary>
    private void ScheduleNotify()
    {
        lock (gate)
        {
            if (notifyScheduled)
            {
                return;
            }
            notifyScheduled = true;
        }
        dispatcher.Dispatch(() =>
        {
            lock (gate)
            {
                notifyScheduled = false;
            }
            drainCallback();
        });
    }

    /// <summary>Removes and returns all pending operations in write order (main thread).</summary>
    public List<SharedCoreWriteOp> Drain()
    {
        lock (gate)
        {
            var result = new List<SharedCoreWriteOp>(pending.Count);
            result.AddRange(pending);
            pending.Clear();
            return result;
        }
    }

    /// <summary>Removes all pending operations (a new stream supersedes the parse).</summary>
    public void Clear()
    {
        lock (gate)
        {
            pending.Clear();
        }
    }
}
