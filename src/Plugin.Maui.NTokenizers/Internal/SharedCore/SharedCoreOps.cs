namespace Plugin.Maui.NTokenizers.Internal.SharedCore;

/// <summary>
/// The shared op dispatch: one <see cref="SharedCoreWriteOp"/> applied to a
/// <see cref="SharedCoreSink"/>. The single mapping the production backend
/// (<see cref="CoreViewBase"/>'s drain/replay) and the test harness share — a
/// copied switch would test the copy and drift when an op kind is added.
/// </summary>
internal static class SharedCoreOps
{
    internal static void Apply(SharedCoreSink sink, SharedCoreWriteOp op)
    {
        switch (op.Op)
        {
            case SharedCoreOp.PushFrame:
                sink.PushFrame(op.Frame);
                break;
            case SharedCoreOp.PopFrame:
                sink.PopFrame();
                break;
            case SharedCoreOp.Write:
                sink.Write(op.Text, op.FontStyle, op.Weight, op.Color, op.Monospace, op.Decoration, op.Href, op.Preformatted);
                break;
            case SharedCoreOp.WriteIcon:
                sink.WriteIcon(op.Icon!.Value, op.Color, op.Href);
                break;
            case SharedCoreOp.WriteImage:
                sink.WriteImage(op.Text, op.Color, op.Href!, op.ImageWidth, op.ImageHeight);
                break;
            case SharedCoreOp.WriteCodeHeader:
                sink.WriteCodeHeader(op.Text);
                break;
            case SharedCoreOp.TableEvent:
                sink.TableEvent(op.TableEventKind, op.Alignments);
                break;
            case SharedCoreOp.BlankLine:
                sink.BlankLine();
                break;
            case SharedCoreOp.HorizontalRule:
                sink.HorizontalRule(op.RuleMaxWidth);
                break;
            case SharedCoreOp.EnsureNewLine:
                sink.EnsureNewLine();
                break;
            case SharedCoreOp.FinishLine:
                sink.FinishLine();
                break;
        }
    }
}