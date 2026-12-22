using Microsoft.Maui.Graphics;
using NTokenizers.Markdown.Metadata;
using Plugin.Maui.NTokenizers.Internal;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers.Tests.Harness;

/// <summary>
/// The headless writer: appends every <see cref="ISharedCoreWriter"/> call to an op
/// list, 1:1 with <see cref="SharedCoreOpQueue"/>'s mapping (no lock, no dispatcher —
/// the harness runs the parse on its own thread and applies the ops synchronously).
/// </summary>
internal sealed class OpRecorder : ISharedCoreWriter
{
    public List<SharedCoreWriteOp> Ops { get; } = [];

    public void PushFrame(FrameSpec spec) =>
        Ops.Add(new SharedCoreWriteOp(SharedCoreOp.PushFrame, string.Empty, FontStyleType.Normal, 0, Colors.Black, false, Frame: spec));

    public void PopFrame() =>
        Ops.Add(new SharedCoreWriteOp(SharedCoreOp.PopFrame, string.Empty, FontStyleType.Normal, 0, Colors.Black, false));

    public void Write(string text, FontStyleType fontStyle, int weight, Color color, bool monospace, SharedCoreDecoration decoration = SharedCoreDecoration.None, string? href = null, bool preformatted = false) =>
        Ops.Add(new SharedCoreWriteOp(SharedCoreOp.Write, text, fontStyle, weight, color, monospace, decoration, href, Preformatted: preformatted));

    public void WriteIcon(InlineIconKind icon, Color color, string? href = null) =>
        Ops.Add(new SharedCoreWriteOp(SharedCoreOp.WriteIcon, string.Empty, FontStyleType.Normal, 0, color, false, Href: href, Icon: icon));

    public void WriteImage(string label, Color color, string href, int? width, int? height) =>
        Ops.Add(new SharedCoreWriteOp(SharedCoreOp.WriteImage, label, FontStyleType.Normal, 0, color, false, Href: href, ImageWidth: width, ImageHeight: height));

    public void WriteCodeHeader(string label = "") =>
        Ops.Add(new SharedCoreWriteOp(SharedCoreOp.WriteCodeHeader, label, FontStyleType.Normal, 0, Colors.Black, false));

    public void TableEvent(SharedCoreTableEventKind kind, IReadOnlyList<Justify>? alignments = null) =>
        Ops.Add(new SharedCoreWriteOp(SharedCoreOp.TableEvent, string.Empty, FontStyleType.Normal, 0, Colors.Black, false, TableEventKind: kind, Alignments: alignments));

    public void EnsureNewLine() =>
        Ops.Add(new SharedCoreWriteOp(SharedCoreOp.EnsureNewLine, string.Empty, FontStyleType.Normal, 0, Colors.Black, false));

    public void BlankLine() =>
        Ops.Add(new SharedCoreWriteOp(SharedCoreOp.BlankLine, string.Empty, FontStyleType.Normal, 0, Colors.Black, false));

    public void HorizontalRule(float maxWidth = 0f) =>
        Ops.Add(new SharedCoreWriteOp(SharedCoreOp.HorizontalRule, string.Empty, FontStyleType.Normal, 0, Colors.Black, false, RuleMaxWidth: maxWidth));

    public void FinishLine() =>
        Ops.Add(new SharedCoreWriteOp(SharedCoreOp.FinishLine, string.Empty, FontStyleType.Normal, 0, Colors.Black, false));
}