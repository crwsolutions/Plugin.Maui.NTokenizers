namespace Plugin.Maui.NTokenizers.Internal;

using SharedCoreDecoration = Plugin.Maui.NTokenizers.Internal.SharedCore.SharedCoreDecoration;
// Aliased: the platform implicit usings import both namespaces; the canvas draws the Graphics abstraction.
using IImage = Microsoft.Maui.Graphics.IImage;

/// <summary>
/// One laid-out line. <see cref="Y"/> is the distance from the top of the document;
/// <see cref="BarDepth"/> carries the bar decoration stamped by the active frames.
/// </summary>
internal sealed class LayoutLine
{
    /// <summary>Y position in content coordinates (top of the line).</summary>
    public float Y { get; init; }

    /// <summary>Height of the line including its trailing spacing, in points.</summary>
    public float Height { get; set; }

    /// <summary>
    /// The line's text scale (the composed frame scale — the heading's text-size ratio),
    /// stamped by the sink: the renderer paints the line's runs at TextSize × this scale.
    /// Stamped rather than derived from <see cref="Height"/>, which also carries the line's
    /// bottom margin.
    /// </summary>
    public float Scale { get; init; } = 1f;

    /// <summary>Text content of this line.</summary>
    public List<TextSegment> Segments { get; } = new();

    /// <summary>Bar depth (count of active bar-contributing frames; 0 = no bar) for the bar decoration.</summary>
    public int BarDepth { get; init; }

    /// <summary>Content X offset (the composed prefix width of the active frames).</summary>
    public float ContentX { get; init; }

    /// <summary>
    /// Top inset (points) stamped from the active frames' first-line top padding:
    /// the renderer paints the line's content this far below the line's top, and
    /// <see cref="Height"/> already carries it. 0 for every line but a frame's first.
    /// </summary>
    public float TopInset { get; init; }

    /// <summary>
    /// Left-side marker segments stamped onto the line from the active frame markers
    /// (the list markers): drawn left of <see cref="ContentX"/>, inside the composed
    /// prefix, at their stamped X. Empty for frames without a marker.
    /// </summary>
    public List<TextSegment> Markers { get; } = new();

    /// <summary>
    /// Whether this line is a horizontal rule: the renderer paints one hairline across the
    /// available width, centered in the line box, instead of text.
    /// </summary>
    public bool IsRule { get; set; }

    /// <summary>
    /// The capped width of a rule line (the footnote separator), stamped by the sink
    /// against the pass width; 0 (the default) means the rule spans the full available
    /// width and the renderer derives it from the view width.
    /// </summary>
    public float RuleWidth { get; set; }

    /// <summary>
    /// The bands stamped onto the line from the active band-declaring frames, outermost
    /// first: the renderer paints one straight-edged rectangle per contiguous run of
    /// lines per band level (an inner band's run sits inside its parent's, so nesting
    /// composes). Empty for lines without an active band frame.
    /// </summary>
    public List<LineBand> Bands { get; } = new();

    /// <summary>
    /// The code header strip stamped onto the line by the sink (null for lines without
    /// one): the fenced code block's two-tone strip above the code band, carrying the
    /// copy button. Stamped facts — the renderer paints the strip and the icon from
    /// them, and the view hit-tests clicks against the icon rect.
    /// </summary>
    public LineHeader? CodeHeader { get; set; }

    /// <summary>
    /// Whether this line is a wrap continuation of the previous line (the sink split a
    /// run that no longer fit), stamped by the sink — not a source line break. The
    /// copy collector joins a continuation onto its line without a newline.
    /// </summary>
    public bool IsWrapContinuation { get; set; }

    /// <summary>
    /// The table layout stamped onto the line by the region family (null for lines
    /// without one): the whole table is this one line's content — the line's
    /// <see cref="Height"/> is the table's stamped height, and the renderer paints the
    /// table from the stamped model alone. Refreshed while the region is open (the
    /// sanctioned repaint), sealed on close.
    /// </summary>
    public TableLayout? Table { get; set; }

    /// <summary>
    /// The pan-group stamp (0 = the line is not in a pan group): the id of the
    /// pan-declaring frame active on the line (a region line: the id assigned when its
    /// region opened), from a sink counter zeroed per layout pass — replay is
    /// deterministic and ids are stable across drain batches. The view holds one offset
    /// per group (clamped after every flush/rebuild) and the renderer clips the group's
    /// lines to the viewport and translates them by minus the offset.
    /// </summary>
    public int PanGroupId { get; set; }

    /// <summary>
    /// The line's intrinsic content width in view coordinates (its <see cref="ContentX"/>
    /// plus the end-of-line cursor; a region line: the table's laid-out width), stamped
    /// by the sink at line end (and per flush for a region line): the pan amount the
    /// view clamps its group offset against — the group pans only while the widest
    /// stamped line exceeds the viewport.
    /// </summary>
    public float PanIntrinsicWidth { get; set; }
}

/// <summary>
/// The laid-out table stamped onto a region line by the table layout engine (via the
/// sink): rows of positioned cells with their wrapped, aligned, styled lines. A stamped
/// fact — the renderer paints it from these fields and derives no geometry of its own.
/// </summary>
internal sealed class TableLayout
{
    /// <summary>The laid-out rows, in source order; row 0 is the header.</summary>
    public List<TableRowLayout> Rows { get; } = new();

    /// <summary>Total table width (content-sized, capped by the available width).</summary>
    public float Width;

    /// <summary>Total table height — stamped onto the region line's Height.</summary>
    public float Height;
}

/// <summary>One laid-out table row: its cells plus the row's decoration facts.</summary>
internal sealed class TableRowLayout
{
    /// <summary>The row's cells, left to right (ragged rows pad with empty cells).</summary>
    public List<TableCellLayout> Cells { get; } = new();

    /// <summary>The row's height, including the trailing 1px grid line.</summary>
    public float Height;

    /// <summary>Whether this is the header row (row 0): bold runs, header background.</summary>
    public bool IsHeader;

    /// <summary>Whether this row paints the zebra background (every second body row).</summary>
    public bool IsZebra;
}

/// <summary>
/// One laid-out table cell: its position/size within the table and its wrapped lines.
/// </summary>
internal sealed class TableCellLayout
{
    /// <summary>X offset of the cell's left edge (table coordinates).</summary>
    public float X;

    /// <summary>Y offset of the cell's top edge (table coordinates).</summary>
    public float Y;

    /// <summary>The cell's width (the column width, grid line included).</summary>
    public float Width;

    /// <summary>The cell's height (the row height, grid line included).</summary>
    public float Height;

    /// <summary>The cell's wrapped lines, top to bottom.</summary>
    public List<TableCellLineLayout> Lines { get; } = new();
}

/// <summary>
/// One wrapped line of a table cell: the alignment offset inside the cell and the
/// run fragments, positioned like a layout line's segments (X relative to the line's
/// start). Stamp-only facts — the renderer paints the segments at
/// cell.X + line.X + seg.X.
/// </summary>
internal sealed class TableCellLineLayout
{
    /// <summary>Y offset of the line box (table coordinates, content-aligned).</summary>
    public float Y;

    /// <summary>The line box height (the body line height).</summary>
    public float Height;

    /// <summary>X offset of the line inside the cell (the alignment offset, padding included).</summary>
    public float X;

    /// <summary>The line's total width (the fragments' stamped widths, trailing spaces included).</summary>
    public float Width;

    /// <summary>The run fragments of the line, left to right.</summary>
    public List<TextSegment> Segments { get; } = new();
}

/// <summary>
/// The fenced code block's header strip stamped onto a layout line by the sink: a
/// fixed-height strip above the code band, full band width, with the language label
/// left-aligned and the copy button right-aligned. A stamped fact — the renderer
/// paints it from these fields and the view hit-tests clicks against the icon rect
/// (same coordinates).
/// </summary>
internal sealed class LineHeader
{
    /// <summary>X offset of the strip's left edge (the composed prefix before the code band frame).</summary>
    public float X;

    /// <summary>The strip's fixed height (points).</summary>
    public float Height;

    /// <summary>The strip's background color (a step darker than the code band).</summary>
    public Microsoft.Maui.Graphics.Color Background = Microsoft.Maui.Graphics.Colors.Black;

    /// <summary>
    /// The strip's language label — the fence's language as written (null = no label,
    /// an unknown or empty fence). Drawn left-aligned inside the strip, at
    /// <see cref="LabelX"/>.
    /// </summary>
    public string? Label;

    /// <summary>X offset of the label's text (content coordinates).</summary>
    public float LabelX;

    /// <summary>X offset of the copy icon's square (right-aligned, content coordinates).</summary>
    public float IconX;

    /// <summary>Y offset of the copy icon's square (content coordinates).</summary>
    public float IconY;

    /// <summary>The copy icon's square edge (points).</summary>
    public float IconSize;
}

/// <summary>
/// One background band stamped onto a layout line by the sink: the light background
/// painted from <see cref="X"/> across the remaining width, with the accent bar at
/// <see cref="X"/>. A stamped fact of the line — the renderer derives no geometry of
/// its own.
/// </summary>
internal sealed class LineBand
{
    /// <summary>X offset of the band's left edge (the composed prefix width before the band frame).</summary>
    public float X;

    /// <summary>The light background tint.</summary>
    public Microsoft.Maui.Graphics.Color Background = Microsoft.Maui.Graphics.Colors.White;

    /// <summary>The accent bar color at the band's left edge.</summary>
    public Microsoft.Maui.Graphics.Color Accent = Microsoft.Maui.Graphics.Colors.Black;
}

/// <summary>
/// The inline vector icons a segment can draw instead of text — the renderer paints
/// the icon's geometry (no font, no underline). A stamped kind, never a glyph lookup:
/// the icon renders identically whatever the body font is.
/// </summary>
internal enum InlineIconKind
{
    /// <summary>A framed picture (the image link-fallback's marker).</summary>
    Picture,
}

/// <summary>A run of text with a specific style on a layout line.</summary>
internal sealed class TextSegment
{
    /// <summary>The text to draw.</summary>
    public string Text = "";

    /// <summary>
    /// The vector icon this segment draws instead of text (null = a text run). The
    /// stamped width is the icon's square plus one space of gap to the following run;
    /// the renderer draws the icon centered in the line box, never underlined.
    /// </summary>
    public InlineIconKind? Icon;

    /// <summary>X offset from the start of the line.</summary>
    public float X;

    /// <summary>Width of this segment in points.</summary>
    public float Width;

    /// <summary>Font style type (normal or italic).</summary>
    public Microsoft.Maui.Graphics.FontStyleType FontStyle;

    /// <summary>Font weight (e.g. <see cref="Microsoft.Maui.Graphics.FontWeights.Normal"/> or <see cref="Microsoft.Maui.Graphics.FontWeights.Bold"/>).</summary>
    public int Weight;

    /// <summary>Text color.</summary>
    public Microsoft.Maui.Graphics.Color Color = Microsoft.Maui.Graphics.Colors.Black;

    /// <summary>Whether this run uses the monospace font family (inline code).</summary>
    public bool Monospace;

    /// <summary>Paint decoration of this run (strike, sub/sup shift, mark band).</summary>
    public SharedCoreDecoration Decoration;

    /// <summary>
    /// The hyperlink target stamped from a link run (null for plain text). The renderer
    /// paints the underline; the view hit-tests pointer clicks against it. A label that
    /// wraps carries the same target on every fragment, so a click hits on any line.
    /// </summary>
    public string? Href;

    /// <summary>
    /// The image URL stamped on an image segment (null for every other segment): the
    /// image's identity across its lifetime — the view's scan fetches every URL whose
    /// segment is still a placeholder (<see cref="Image"/> null), and the click
    /// hit-test rides <see cref="Href"/> like a link's.
    /// </summary>
    public string? ImageUrl;

    /// <summary>
    /// The resolved bitmap of an image segment (null = the placeholder: the renderer
    /// draws the icon+label unit as the fallback does). Stamped from the view-held
    /// image store at layout time — a late arrival is a replay, not a mutation.
    /// </summary>
    public IImage? Image;

    /// <summary>
    /// The resolved bitmap's display height in points (the sink's sizing rule; the
    /// width rides <see cref="Width"/>). The renderer centers the bitmap vertically
    /// in the line box — the line's height grew to carry it. 0 for a placeholder.
    /// </summary>
    public float ImageHeight;

    /// <summary>
    /// The placeholder label's X offset from the segment's start (the icon's painted
    /// square plus its gap, scaled with the line): the renderer draws the placeholder
    /// as today's icon+label unit from the one stamped segment. 0 when the segment
    /// carries no label or is resolved.
    /// </summary>
    public float ImageLabelOffset;
}
