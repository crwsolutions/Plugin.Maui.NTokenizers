using Microsoft.Maui.Graphics;

namespace Plugin.Maui.NTokenizers.Internal.SharedCore;

/// <summary>
/// One operation of the shared-core write stream — the forward-only output the block
/// contexts produce and a backend consumes. The surface mirrors the console renderer's
/// <c>MarkdownStream</c> (NTokenizers.Extensions.Spectre.Console, Writers/MarkdownStream.cs):
/// the console backend applies it to the ANSI cursor, the MAUI backend replays it into the
/// <see cref="SharedCoreSink"/> geometry writer.
/// </summary>
internal enum SharedCoreOp
{
    /// <summary>Pushes a blockquote frame: every line written while it is active carries one bar level.</summary>
    PushQuote,

    /// <summary>Pops the blockquote frame (the block completed).</summary>
    PopQuote,

    /// <summary>Writes text (see <see cref="SharedCoreWriteOp.Text"/>); '\n' terminates lines, as in the console.</summary>
    Write,

    /// <summary>Emits a line that carries only the left side (block separation; the bar continues over it).</summary>
    BlankLine,

    /// <summary>Emits the horizontal-rule line (a full-width rule across the available width).</summary>
    HorizontalRule,

    /// <summary>Ends the current line only if it was started.</summary>
    EnsureNewLine,

    /// <summary>Ends the final line of a block.</summary>
    FinishLine,
}

/// <summary>
/// One <see cref="SharedCoreOp"/> with its payload. <see cref="Text"/>, <see cref="FontStyle"/>,
/// <see cref="Weight"/>, <see cref="Color"/>, <see cref="Monospace"/> and <see cref="Decoration"/>
/// carry meaning only for <see cref="SharedCoreOp.Write"/>.
/// </summary>
internal sealed record SharedCoreWriteOp(
    SharedCoreOp Op,
    string Text,
    FontStyleType FontStyle,
    int Weight,
    Color Color,
    bool Monospace,
    SharedCoreDecoration Decoration = SharedCoreDecoration.None);

/// <summary>
/// The core's output contract. A block context (the parse thread) writes to it; a backend
/// decides what a write means — the console cursor, or queued geometry for the MAUI view.
/// </summary>
internal interface ISharedCoreWriter
{
    /// <summary>Pushes a blockquote frame (one bar level + indent + padding for every active line).</summary>
    void PushQuoteFrame();

    /// <summary>Pops the blockquote frame.</summary>
    void PopQuoteFrame();

    /// <summary>
    /// Writes text; '\n' in the text terminates lines (a trailing '\n' ends the text's last
    /// line). <paramref name="monospace"/> selects the monospace family for the run (inline code);
    /// <paramref name="decoration"/> adds a paint decoration (strike, sub/sup shift, mark band)
    /// to the run.
    /// </summary>
    void Write(string text, FontStyleType fontStyle, int weight, Color color, bool monospace, SharedCoreDecoration decoration = SharedCoreDecoration.None);

    /// <summary>Ends the current line only if it was started.</summary>
    void EnsureNewLine();

    /// <summary>Emits a line that carries only the left side (block separation).</summary>
    void BlankLine();

    /// <summary>Emits the horizontal-rule line across the available width (console: a run of '─').</summary>
    void HorizontalRule();

    /// <summary>Ends the final line of a block.</summary>
    void FinishLine();
}
