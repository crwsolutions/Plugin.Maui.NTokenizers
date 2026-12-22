using Microsoft.Maui.Graphics;
using NTokenizers.Markdown.Metadata;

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
    /// <summary>Pushes a block-declared left-side frame (see <see cref="SharedCoreWriteOp.Frame"/>).</summary>
    PushFrame,

    /// <summary>Pops the left-side frame (the block completed).</summary>
    PopFrame,

    /// <summary>Writes text (see <see cref="SharedCoreWriteOp.Text"/>); '\n' terminates lines, as in the console.</summary>
    Write,

    /// <summary>Writes an inline vector icon at the cursor (see <see cref="SharedCoreWriteOp.Icon"/>).</summary>
    WriteIcon,

    /// <summary>
    /// Writes an image (see <see cref="SharedCoreWriteOp.Text"/> for the label and
    /// <see cref="SharedCoreWriteOp.Href"/> for the URL): the facts the sink interprets
    /// at layout time — the view-held image store decides between the icon+label
    /// fallback, a placeholder and the resolved bitmap.
    /// </summary>
    WriteImage,

    /// <summary>Emits the fenced code block's header strip line (its label rides <see cref="SharedCoreWriteOp.Text"/>).</summary>
    WriteCodeHeader,

    /// <summary>
    /// Carries one table-region event (see <see cref="SharedCoreWriteOp.TableEventKind"/> and
    /// <see cref="SharedCoreWriteOp.Alignments"/>): the region-family block's lifecycle on the
    /// otherwise forward-only stream — Open/Row/Cell/Alignments/Close. Cell content rides the
    /// regular <see cref="Write"/>/<see cref="WriteIcon"/> ops while the region is open.
    /// </summary>
    TableEvent,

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
/// The left-side frame a block recipe declares when it opens: the width it contributes to
/// the prefix of every line written while it is active, whether it contributes one bar
/// level (a decorated left-side band) to those lines, and — for a marker frame — the
/// marker text it contributes. The geometry is computed by the recipe from
/// <see cref="MarkdownStyle"/> — the core only carries the declaration.
/// </summary>
/// <param name="Width">Prefix width the frame contributes (points); applies to frames without a marker.</param>
/// <param name="ContributesBarLevel">Whether the frame adds one bar level to its lines.</param>
/// <param name="Marker">
/// The first-line marker text (console: the item frame's marker, written on the line's
/// first line and gutter whitespace of the same width thereafter). When set, the frame is
/// a marker frame with a fixed gutter — the measured width of the body font's widest
/// two-digit number cell plus one measured space of gap — so every item's content starts
/// at the same column whatever its marker (a model decision beyond the console, where the
/// marker length varies per item). The sink measures the gutter, because only the layout
/// pass knows the font metrics; the recipe declares no <see cref="Width"/>.
/// </param>
/// <param name="LineScale">
/// Text-size multiplier applied to every line while the frame is active (the console
/// renders heading levels as bigger text; the sink stamps it on the lines it emits and
/// the renderer paints them at the scaled size). Null (the default) keeps the body size —
/// nullable so that <c>default(FrameSpec)</c> (whose zeroed fields bypass the default
/// parameter values) can never zero the composed scale; a frame that carries no scale
/// simply omits it.
/// </param>
/// <param name="BottomMargin">
/// Extra breathing room (points) added under every line written while the frame is
/// active — the scaled line box otherwise leaves the glyphs almost touching the next
/// line. 0 (the default) keeps the plain line height.
/// </param>
/// <param name="FirstLineTopPadding">
/// Extra space (points) above the frame's first line: the sink grows that line's
/// height by it and stamps it as the line's top inset, so the content paints below
/// the gap while the band (when one is declared) covers it. The code frame declares
/// it — the clearance between the header strip and the first code line. 0 (the
/// default) keeps the plain line height.
/// </param>
/// <param name="RightInset">
/// The right-side inset (points) the frame's content keeps from the pass's right
/// edge — <see cref="Width"/> mirrored: the wrap width shrinks by it, while a band
/// (when declared) still runs to the edge. The code frame declares it so the code
/// text insets on both sides. 0 (the default) lets the content wrap at the edge.
/// </param>
/// <param name="BandBackground">
/// The light background color of the band the frame paints: the sink stamps it (with
/// the band's left edge) on every line written while the frame is active, and the
/// renderer paints one straight-edged rectangle per contiguous run of such lines,
/// across the full remaining width. Null (the default): the frame paints no band.
/// </param>
/// <param name="BandAccent">
/// The accent color of the band's left-edge bar. Defaults to <see cref="BandBackground"/>
/// when null; meaningful only when a band background is declared.
/// </param>
/// <param name="MarkerColor">
/// The paint color of the marker text (marker frames only). Null (the default): the body
/// text color. A recipe declares it when the surrounding block paints its content in a
/// single inherited color (the context's content color), so the marker cascades with it.
/// </param>
/// <param name="IsPanGroup">
/// Whether the frame's content is a pan group: while it is active the sink stops
/// word-wrapping (a line ends only at '\n' — pre semantics, one source line one laid-out
/// line) and stamps a pan-group id plus the line's intrinsic width on every born line,
/// so the view can pan over-wide content horizontally and the renderer clips it to the
/// group's viewport. The pan group is the generic vocabulary; which block declares one
/// (fenced/indented code, the standalone code views) is the recipe's knowledge. False
/// (the default): the frame wraps like any other.
/// </param>
internal readonly record struct FrameSpec(float Width, bool ContributesBarLevel, string? Marker = null, float? LineScale = null, float BottomMargin = 0f, Color? BandBackground = null, Color? BandAccent = null, Color? MarkerColor = null, float FirstLineTopPadding = 0f, float RightInset = 0f, bool IsPanGroup = false);

/// <summary>
/// The lifecycle events of a table region (<see cref="SharedCoreOp.TableEvent"/>): the
/// region opens when the table token arrives, one event per row and per cell as the
/// sub-parse streams, the column alignments when the alignment row arrives (or not at
/// all — then every column is left), and the region closes when the sub-parse ends.
/// Cell content is not an event: it rides the regular <see cref="SharedCoreOp.Write"/>
/// and <see cref="SharedCoreOp.WriteIcon"/> ops while the region is open.
/// </summary>
internal enum SharedCoreTableEventKind
{
    /// <summary>The table region opens (the line is born at the current cursor).</summary>
    Open,

    /// <summary>A new row starts.</summary>
    Row,

    /// <summary>A new cell starts in the current row.</summary>
    Cell,

    /// <summary>The column alignments arrive (per column; may be null — all left).</summary>
    Alignments,

    /// <summary>The table region closes; the content after it starts below it.</summary>
    Close,
}

/// <summary>
/// One <see cref="SharedCoreOp"/> with its payload. <see cref="Text"/>, <see cref="FontStyle"/>,
/// <see cref="Weight"/>, <see cref="Color"/>, <see cref="Monospace"/>, <see cref="Decoration"/>,
/// <see cref="Href"/> and <see cref="Preformatted"/> carry meaning only for <see cref="SharedCoreOp.Write"/>,
/// <see cref="Icon"/> and <see cref="Color"/>/<see cref="Href"/> for <see cref="SharedCoreOp.WriteIcon"/>,
/// <see cref="Text"/>/<see cref="Href"/>/<see cref="Color"/>/
/// <see cref="ImageWidth"/>/<see cref="ImageHeight"/> for
/// <see cref="SharedCoreOp.WriteImage"/>, <see cref="Frame"/> for <see cref="SharedCoreOp.PushFrame"/>, <see cref="RuleMaxWidth"/>
/// for <see cref="SharedCoreOp.HorizontalRule"/>, <see cref="Text"/> for
/// <see cref="SharedCoreOp.WriteCodeHeader"/> (the strip's language label), and
/// <see cref="TableEventKind"/>/<see cref="Alignments"/> for
/// <see cref="SharedCoreOp.TableEvent"/>.
/// </summary>
internal sealed record SharedCoreWriteOp(
    SharedCoreOp Op,
    string Text,
    FontStyleType FontStyle,
    int Weight,
    Color Color,
    bool Monospace,
    SharedCoreDecoration Decoration = SharedCoreDecoration.None,
    string? Href = null,
    FrameSpec Frame = default,
    float RuleMaxWidth = 0f,
    InlineIconKind? Icon = null,
    SharedCoreTableEventKind TableEventKind = SharedCoreTableEventKind.Open,
    IReadOnlyList<Justify>? Alignments = null,
    bool Preformatted = false,
    int? ImageWidth = null,
    int? ImageHeight = null);

/// <summary>
/// The core's output contract. A block context (the parse thread) writes to it; a backend
/// decides what a write means — the console cursor, or queued geometry for the MAUI view.
/// </summary>
internal interface ISharedCoreWriter
{
    /// <summary>Pushes a block-declared left-side frame (its width and bar level apply to every active line).</summary>
    void PushFrame(FrameSpec spec);

    /// <summary>Pops the left-side frame.</summary>
    void PopFrame();

    /// <summary>
    /// Writes text; '\n' in the text terminates lines (a trailing '\n' ends the text's last
    /// line). <paramref name="monospace"/> selects the monospace family for the run (inline code);
    /// <paramref name="decoration"/> adds a paint decoration (strike, sub/sup shift, mark band)
    /// to the run; <paramref name="href"/> stamps the run as a link (its target, carried onto
    /// every fragment when the label wraps); <paramref name="preformatted"/> marks the run as
    /// pre-formatted code (the context's pre state — never inferred from the monospace family,
    /// which prose inline code and HTML tags share): the backend keeps such a run unsplit —
    /// an over-wide word overflows instead of breaking mid-word like prose.
    /// </summary>
    void Write(string text, FontStyleType fontStyle, int weight, Color color, bool monospace, SharedCoreDecoration decoration = SharedCoreDecoration.None, string? href = null, bool preformatted = false);

    /// <summary>
    /// Writes an inline vector icon at the cursor: the backend stamps a segment the
    /// renderer draws as geometry (no font glyph, never underlined). The icon occupies
    /// its square plus one space of gap, so the following run keeps its separation;
    /// <paramref name="href"/> makes the icon part of a link (clickable like the label).
    /// </summary>
    void WriteIcon(InlineIconKind icon, Color color, string? href = null);

    /// <summary>
    /// Writes an image: <paramref name="label"/> is the fallback label (alt → title →
    /// URL, computed by the caller) and <paramref name="href"/> the image URL — both
    /// ride the stamped segment for the click hit-test. <paramref name="width"/> and
    /// <paramref name="height"/> are the <c>=WxH</c> size hints from the image
    /// metadata (null = unspecified). The op carries facts only: the backend decides
    /// at layout time how the image renders (fallback, placeholder or bitmap).
    /// </summary>
    void WriteImage(string label, Color color, string href, int? width, int? height);

    /// <summary>
    /// Emits the fenced code block's header strip: a fixed-height two-tone strip above
    /// the code band with the language label left-aligned and the copy button
    /// right-aligned. The recipe writes the header before pushing the band frame, so
    /// the band's box starts at the first content line; <paramref name="label"/> is
    /// the fence's language as written (empty = no label).
    /// </summary>
    void WriteCodeHeader(string label = "");

    /// <summary>
    /// Emits one table-region lifecycle event (the region family's exclusive output slot):
    /// the region opens, rows and cells start as the sub-parse streams, the column
    /// alignments arrive, and the region closes. While the region is open, cell content
    /// rides <see cref="Write"/>/<see cref="WriteIcon"/> and the backend routes it into
    /// the current cell.
    /// </summary>
    /// <param name="kind">The lifecycle event.</param>
    /// <param name="alignments">For <see cref="SharedCoreTableEventKind.Alignments"/>: the per-column alignment (null = all left).</param>
    void TableEvent(SharedCoreTableEventKind kind, IReadOnlyList<Justify>? alignments = null);

    /// <summary>Ends the current line only if it was started.</summary>
    void EnsureNewLine();

    /// <summary>Emits a line that carries only the left side (block separation).</summary>
    void BlankLine();

    /// <summary>
    /// Emits the horizontal-rule line across the available width (console: a run of '─').
    /// A positive <paramref name="maxWidth"/> caps the rule's width — the footnote
    /// separator is a short rule, not the full width.
    /// </summary>
    void HorizontalRule(float maxWidth = 0f);

    /// <summary>Ends the final line of a block.</summary>
    void FinishLine();
}
