using Microsoft.Maui.Graphics;
using NTokenizers.Markdown;
using NTokenizers.Markdown.Metadata;
using Plugin.Maui.NTokenizers.Internal;

namespace Plugin.Maui.NTokenizers.Internal.SharedCore;

// The internal layout model — aliased: Microsoft.Maui.Graphics has its own
// LayoutLine/TextSegment types.
using LayoutLine = Plugin.Maui.NTokenizers.Internal.LayoutLine;
using TextSegment = Plugin.Maui.NTokenizers.Internal.TextSegment;
// Aliased: the platform implicit usings import both namespaces; the canvas draws the Graphics abstraction.
using IImage = Microsoft.Maui.Graphics.IImage;

/// <summary>
/// The geometry sink of the shared core: a faithful port of the console renderer's
/// <c>MarkdownStream</c> (NTokenizers.Extensions.Spectre.Console, Writers/MarkdownStream.cs):
/// a forward-only line writer with a stack of left-side frames. The console backend (the
/// ANSI cursor) is replaced by geometry: it emits <see cref="LayoutLine"/> objects — the
/// model the <see cref="MarkdownRenderer"/> paints.
///
/// The frame stack is the shared left side: every line a block writes is born with the
/// composed prefix of all active frames, so nested decoration (the blockquote bar, a
/// list marker) is free — a child context never messages the parent. A frame with a
/// marker contributes its marker text on the line's first line (console: the item
/// frame's FirstLine segment) and gutter whitespace of the same width thereafter.
///
/// A prose word wider than the full line breaks mid-word at the wrap boundary
/// (overflow-wrap: anywhere semantics — the console hands an overflowing line to
/// the terminal, which reflows it by breaking mid-word; the geometry backend
/// completes that wrapping itself). Under a pan frame the sink does not wrap at
/// all — one source line is one laid-out line at its intrinsic width, stamped
/// with the pan-group facts — and the over-wide content pans horizontally in
/// the view (the console's terminal reflow has no canvas counterpart).
///
/// The forward-only invariant has one documented exception — the sanctioned repaint the
/// region family was reserved for: the <b>open</b> region line is refreshed until its
/// block closes (stamped facts — the layout model and the height — never content
/// mutation). See <see cref="TableLayoutEngine"/> for the table region's geometry.
/// </summary>
internal sealed class SharedCoreSink
{
    /// <summary>Measures a text run's width in the given style (canvas-backed once available).</summary>
    public delegate float MeasureWidthFunc(string text, FontStyleType style, int weight, bool monospace);

    private sealed class Frame
    {
        public FrameSpec Spec;   // The recipe-declared geometry (prefix width, bar level, marker).
        public bool FirstLineDone;
        public float MarkerWidth; // The gutter's full width (cell + gap), measured once per pass.
        public float CellWidth;   // The fixed cell: the marker's own width when it exceeds the cell.
        public int PanGroupId;    // The pan-group id (pan frames only), assigned on push.
    }

    private const float MarkerGapMinimum = 12f;

    // The code header strip's geometry (points): a fixed height, the copy icon's square
    // and its right-edge margin, the label's left inset. The stamp carries the computed
    // facts, so the renderer and the view's hit-test share one set. The label inset and
    // the icon margin match the code band's content inset, so the label sits above the
    // code's column and the icon above its right edge.
    private const float CodeHeaderHeight = 28f;
    private const float CodeHeaderIconSize = 14f;
    private const float CodeHeaderIconMargin = 6f;
    private const float CodeHeaderLabelInset = 6f;

    /// <summary>
    /// The open region (the region family's exclusive output slot — at most one): the
    /// line the region was born as, the accumulated cell runs (rows → cells → word
    /// segments), the column alignments, and the seal. All block-specific meaning of
    /// the region lives in the recipe that opened it and the layout engine that stamps
    /// it — the sink only owns the slot and routes writes into it.
    /// </summary>
    private sealed class Region
    {
        public LayoutLine Line = null!;
        public List<List<List<TextSegment>>> Rows = new();
        public IReadOnlyList<Justify>? Alignments;
        public List<TextSegment>? CurrentCell;
        public bool Closed;
    }

    private readonly MarkdownStyle _style;
    private readonly MeasureWidthFunc _measure;
    private readonly ImageStore? _images;
    private readonly List<Frame> _frames = new();
    private readonly List<LayoutLine> _lines = new();

    private float _width;
    private float _cursorX; // Content X on the current line (relative to the line's ContentX).
    private float _cursorY;
    private bool _lineStarted;
    private bool _lineHasContent;
    private Region? _region;

    // The pan-group machinery: the id counter (zeroed by Reset(), so a replay
    // reassigns the same ids — offsets survive resize and font change) and the depth
    // of active pan frames (the no-wrap switch: while a pan frame is on the stack the
    // sink stops word-wrapping — a line ends only at '\n').
    private int _panGroupCounter;
    private int _panDepth;

    public IReadOnlyList<LayoutLine> Lines => _lines;

    public float ContentHeight => _lines.Count == 0 ? 0 : _lines[^1].Y + _lines[^1].Height;

    private float LineHeight => (float)(_style.TextSize + _style.LineSpacing);

    /// <summary>
    /// The frame stack's composed text scale (the console's bigger heading text): the
    /// product of the active frames' line scales; 1 outside any scaled frame.
    /// </summary>
    private float CurrentLineScale
    {
        get
        {
            float scale = 1f;
            foreach (var f in _frames)
            {
                scale *= f.Spec.LineScale ?? 1f;
            }
            return scale;
        }
    }

    /// <summary>
    /// The composed bottom margin: the sum of the active frames' declared bottom margins
    /// (the heading recipe declares breathing room under its scaled lines).
    /// </summary>
    private float CurrentLineBottomMargin
    {
        get
        {
            float m = 0f;
            foreach (var f in _frames)
            {
                m += f.Spec.BottomMargin;
            }
            return m;
        }
    }

    /// <summary>
    /// The line height of the current line: the frame stack's composed text scale (the
    /// console's bigger heading text) times the body line height, plus the composed
    /// bottom margin.
    /// </summary>
    private float CurrentLineHeight => LineHeight * CurrentLineScale + CurrentLineBottomMargin;

    /// <param name="style">The typographic style the recipes and lines read.</param>
    /// <param name="measure">The text measurement callback (canvas-backed in the view).</param>
    /// <param name="images">
    /// The view-held image store (null = image mode off: every image renders as the
    /// icon+label fallback). Layout-time knowledge — the ops carry facts only.
    /// </param>
    internal SharedCoreSink(MarkdownStyle style, MeasureWidthFunc measure, ImageStore? images = null)
    {
        _style = style;
        _measure = measure;
        _images = images;
    }

    /// <summary>
    /// Width of the layout pass. Unlike the console's cached window width, the width is a
    /// parameter of the pass: a resize is a new layout pass, not a mutation.
    /// </summary>
    public void SetWidth(float width) => _width = MathF.Max(1f, width);

    /// <summary>
    /// Clears all state (frames, lines, cursor) so a new layout pass can replay the write
    /// stream from the top. A resize or a remeasure is a new pass, not a mutation.
    /// </summary>
    public void Reset()
    {
        _frames.Clear();
        _lines.Clear();
        _cursorX = 0;
        _cursorY = 0;
        _lineStarted = false;
        _lineHasContent = false;
        _region = null;
        _panGroupCounter = 0;
        _panDepth = 0;
    }

    // -- The region slot (the region family's exclusive output) --------------------------

    /// <summary>
    /// Dispatches one table-region lifecycle event (see <see cref="TableLayoutEngine"/>
    /// for the geometry). Open ends the current line and births the region line with
    /// the composed left side (a table inside a quote or container inherits its
    /// bar/band for free); Row/Cell/Alignments accumulate the runs; Write/WriteIcon
    /// while the region is open route into the current cell; Close seals the region
    /// and advances the cursor past it, so the separation blank line and later blocks
    /// start below it.
    /// </summary>
    public void TableEvent(SharedCoreTableEventKind kind, IReadOnlyList<Justify>? alignments = null)
    {
        switch (kind)
        {
            case SharedCoreTableEventKind.Open:
                if (_region is { Closed: false })
                {
                    break; // a second Open while open: ignore (defensive)
                }
                EndLine();
                StartLine();
                var line = _lines[^1];
                line.Height = 0; // the flush stamps the table's height
                _lineStarted = false; // content rides the cells, never the line
                // The region line carries a pan-group id of its own (the id counter is
                // the pass-deterministic one): the table pans when it cannot fit even
                // at its column floors — the flush stamps the intrinsic width.
                line.PanGroupId = ++_panGroupCounter;
                _region = new Region { Line = line };
                break;

            case SharedCoreTableEventKind.Row:
                if (_region is { Closed: false })
                {
                    _region.Rows.Add(new List<List<TextSegment>>());
                }
                break;

            case SharedCoreTableEventKind.Cell:
                if (_region is { Closed: false })
                {
                    if (_region.Rows.Count == 0)
                    {
                        _region.Rows.Add(new List<List<TextSegment>>());
                    }
                    _region.CurrentCell = new List<TextSegment>();
                    _region.Rows[^1].Add(_region.CurrentCell);
                }
                break;

            case SharedCoreTableEventKind.Alignments:
                if (_region is { Closed: false })
                {
                    _region.Alignments = alignments;
                }
                break;

            case SharedCoreTableEventKind.Close:
                if (_region is not { Closed: false })
                {
                    break;
                }
                FlushRegion();
                _region.Closed = true;
                _cursorY = _region.Line.Y + _region.Line.Height;
                _lineStarted = false;
                _lineHasContent = false;
                break;
        }
    }

    /// <summary>
    /// Lays out the open region once per drain batch (and once after a replay): the
    /// deferred layout keeps the re-measure cost at one pass per batch instead of per
    /// op. No-op when no region is open (the common case — existing blocks are unperturbed).
    /// </summary>
    public void Flush()
    {
        if (_region is { Closed: false })
        {
            FlushRegion();
        }
    }

    /// <summary>Runs the layout engine over the accumulated runs and stamps the result on the region line.</summary>
    private void FlushRegion()
    {
        var region = _region;
        if (region is null)
        {
            return;
        }
        var available = MathF.Max(1f, _width - region.Line.ContentX);
        var layout = TableLayoutEngine.Layout(region.Rows, region.Alignments, _style, _measure, available);
        region.Line.Table = layout;
        region.Line.Height = layout.Height;
        // The region line's intrinsic width: the table's laid-out extent from the
        // view's left edge — the pan amount the view clamps against (a table that
        // fits never overflows; shrink-toward-floor stays the table's own rule).
        region.Line.PanIntrinsicWidth = region.Line.ContentX + layout.Width;
    }

    /// <summary>The region's current cell, creating one lazily when a write arrives without a Cell event.</summary>
    private List<TextSegment> CurrentCellOrAdd()
    {
        var region = _region!;
        if (region.CurrentCell is null)
        {
            if (region.Rows.Count == 0)
            {
                region.Rows.Add(new List<List<TextSegment>>());
            }
            region.CurrentCell = new List<TextSegment>();
            region.Rows[^1].Add(region.CurrentCell);
        }
        return region.CurrentCell;
    }

    // -- The left side (frame stack) ---------------------------------------------------

    /// <summary>
    /// Pushes a block-declared frame: its spec (computed by the block recipe) contributes
    /// prefix width to every line written while it is active, and — when the frame
    /// contributes a bar level — one bar for the renderer to paint on those lines.
    /// </summary>
    public void PushFrame(FrameSpec spec)
    {
        var frame = new Frame { Spec = spec };
        if (spec.IsPanGroup)
        {
            // The id comes from the pass-deterministic counter: replay reassigns the
            // same ids, so the view's per-group offsets line up across replays.
            frame.PanGroupId = ++_panGroupCounter;
            _panDepth++;
        }

        _frames.Add(frame);
    }

    public void PopFrame()
    {
        if (_frames.Count > 0)
        {
            var frame = _frames[^1];
            if (frame.Spec.IsPanGroup)
            {
                _panDepth--;
            }

            _frames.RemoveAt(_frames.Count - 1);
        }
    }

    /// <summary>The composed bar depth: the count of active bar-contributing frames.</summary>
    private int ComposedBarDepth
    {
        get
        {
            var depth = 0;
            foreach (var f in _frames)
            {
                if (f.Spec.ContributesBarLevel)
                {
                    depth++;
                }
            }
            return depth;
        }
    }

    private float PrefixWidth
    {
        get
        {
            float w = 0;
            foreach (var f in _frames)
            {
                w += FrameWidth(f);
            }
            return w;
        }
    }

    /// <summary>
    /// The composed right inset: the sum of the active frames' declared right insets —
    /// the space the content keeps from the pass's right edge (the mirror of the prefix
    /// width; a band still runs to the edge, only the wrap shrinks).
    /// </summary>
    private float RightInset
    {
        get
        {
            float w = 0;
            foreach (var f in _frames)
            {
                w += f.Spec.RightInset;
            }
            return w;
        }
    }

    /// <summary>
    /// The frame's prefix width: a marker frame reserves a gutter of at least a fixed
    /// cell — the measured width of the body font's widest two-digit number cell plus
    /// the gap — so every item's content starts at the same column regardless of its
    /// marker (a model decision beyond the console, where the marker length varies per
    /// item; only the layout pass knows the font metrics, so the measurement lives here
    /// and is cached per frame for the pass). A marker wider than the cell (a three-digit
    /// number, > 99) pushes the content past the cell — the cell is a minimum, not a
    /// clip; a plain frame carries the recipe-declared width.
    /// </summary>
    private float FrameWidth(Frame f)
    {
        if (f.Spec.Marker is null)
        {
            return f.Spec.Width;
        }

        if (f.MarkerWidth <= 0f)
        {
            var (markerStyle, markerWeight, _) = _style.GetStyle(MarkdownTokenType.Text);

            // The gutter's fixed part is sized by the widest marker the list produces —
            // the body font's two-digit number cell — not by this frame's own marker: a
            // bullet and '22.' share the column. The gap (a minimum between marker and
            // text) adds on top; a marker wider than the cell (100+) extends the gutter
            // by its own overflow, so the text shifts as agreed.
            var cell = _measure("00", markerStyle, markerWeight, monospace: false);
            var gap = MathF.Max(_measure(" ", markerStyle, markerWeight, monospace: false), MarkerGapMinimum);
            var marker = _measure(f.Spec.Marker, markerStyle, markerWeight, monospace: false);
            f.CellWidth = MathF.Max(cell, marker);
            f.MarkerWidth = f.CellWidth + gap;
        }

        return f.MarkerWidth;
    }

    // -- Lines --------------------------------------------------------------------------

    private void StartLine()
    {
        if (_lineStarted)
        {
            return;
        }

        // The line is born with the composed left side of all active frames
        // (console: EnsurePrefixed — the prefix is written once, at line start).
        var scale = CurrentLineScale;

        // The composed first-line top inset: the frames still on their first line
        // contribute their declared top padding (the code frame's clearance above
        // the first code line). The line's height carries it, so the cursor and
        // the band box advance past the gap.
        float topInset = 0f;
        foreach (var f in _frames)
        {
            if (!f.FirstLineDone)
            {
                topInset += f.Spec.FirstLineTopPadding;
            }
        }

        // The innermost active pan frame stamps its group id on the line (the pan
        // group is the line's translation unit; a nested pan frame wins). WrapCode
        // reinterprets the pan frames' wide content as wrapped: no group is stamped,
        // so every line is an ordinary line — no clip, no translation, no gesture claim.
        var panGroupId = 0;
        if (!_style.WrapCode)
        {
            foreach (var f in _frames)
            {
                if (f.Spec.IsPanGroup)
                {
                    panGroupId = f.PanGroupId;
                }
            }
        }

        var line = new LayoutLine
        {
            Y = _cursorY,
            Height = CurrentLineHeight + topInset,
            Scale = scale,
            BarDepth = ComposedBarDepth,
            ContentX = PrefixWidth,
            TopInset = topInset,
            PanGroupId = panGroupId,
        };

        // The walk composes the line's left side, frame by frame:
        // - a band-declaring frame stamps its band (left edge = the prefix width before
        //   it, colors from the spec) — the renderer paints the background per contiguous
        //   run, so a nested band composes inside its parent's;
        // - a frame with a marker stamps its marker text on the line's first line
        //   (console: EnsurePrefixed writes each frame's first-line segment); on
        //   continuation lines (FirstLineDone) the marker becomes gutter whitespace,
        //   already accounted for by ContentX. The marker text is drawn at the gutter's
        //   left edge; the content starts after the cell (or the marker's own width when
        //   wider) plus the gap.
        var prefixX = 0f;
        foreach (var f in _frames)
        {
            if (f.Spec.BandBackground is { } bandBackground)
            {
                line.Bands.Add(new LineBand
                {
                    X = prefixX,
                    Background = bandBackground,
                    Accent = f.Spec.BandAccent ?? bandBackground,
                });
            }

            if (f.Spec.Marker is { } marker && !f.FirstLineDone)
            {
                var (markerStyle, markerWeight, markerColor) = _style.GetStyle(MarkdownTokenType.Text);
                line.Markers.Add(new TextSegment
                {
                    Text = marker,
                    X = prefixX,
                    Width = f.CellWidth,
                    FontStyle = markerStyle,
                    Weight = markerWeight,
                    Color = f.Spec.MarkerColor ?? markerColor,
                    Monospace = false,
                    Decoration = SharedCoreDecoration.None,
                });
            }

            prefixX += FrameWidth(f);
        }

        _lines.Add(line);
        _lineStarted = true;
        _lineHasContent = false;
        _cursorX = 0;
    }

    private void EndLine()
    {
        if (!_lineStarted)
        {
            return;
        }

        AlignBlockImage(_lines[^1]);

        // The line's stamped height advances the cursor — every line is born with the
        // composed line height, except the code header strip, which carries its fixed
        // height and must not advance by the composed one.
        var height = _lines[^1].Height;

        // A pan-group line stamps its intrinsic content width at line end: the line's
        // left edge plus the end-of-line cursor, in view coordinates — the extent the
        // view pans against (the group pans only while the widest stamped line exceeds
        // the viewport).
        if (_lines[^1].PanGroupId > 0)
        {
            _lines[^1].PanIntrinsicWidth = _lines[^1].ContentX + _cursorX;
        }

        _lineStarted = false;
        _lineHasContent = false;
        _cursorX = 0;
        _cursorY += height;

        // Every active frame moves to its continuation (gutter) form (console: EndLine):
        // a marker frame's marker becomes gutter whitespace; a bar frame's band is
        // geometry and does not change.
        foreach (var f in _frames)
        {
            f.FirstLineDone = true;
        }
    }

    /// <summary>
    /// Offsets a block image's segments inside the frame's content box
    /// (<c>ContentX</c> to the available right edge): a line whose only content is
    /// one resolved image (plus whitespace-only segments) aligns per the style —
    /// single-line alignment, no float semantics (no text flows beside a block
    /// image). Any real text, a second image or a placeholder (the decision table:
    /// resolved only) leaves the line untouched. The segments' X offsets move; the
    /// cursor and the hit-test ride them.
    /// </summary>
    private void AlignBlockImage(LayoutLine line)
    {
        if (_images is not { Enabled: true } || _style.ImageAlignment == MarkdownImageAlignment.Left)
        {
            return;
        }

        TextSegment? image = null;
        foreach (var seg in line.Segments)
        {
            if (seg.ImageUrl is null)
            {
                if (!string.IsNullOrWhiteSpace(seg.Text))
                {
                    return; // real text beside the image: an inline image, never aligns
                }
                continue; // a whitespace-only segment rides the offset
            }

            if (seg.Image is null || image is not null)
            {
                return; // a placeholder or a second image: not the block-image shape
            }

            image = seg;
        }

        if (image is null)
        {
            return;
        }

        var available = _width - line.ContentX - RightInset;
        var offset = _style.ImageAlignment == MarkdownImageAlignment.Center
            ? (available - image.Width) / 2f
            : available - image.Width;
        if (offset <= 0f)
        {
            return;
        }

        foreach (var seg in line.Segments)
        {
            seg.X += offset;
        }
    }

    /// <summary>Ends the current line only if it was started (console: EnsureNewLine).</summary>
    public void EnsureNewLine() => EndLine();

    /// <summary>
    /// Emits a line that carries only the left side (console: BlankLine): an empty line
    /// with the current depth, so the quote bar continues over the blank line.
    /// </summary>
    public void BlankLine()
    {
        EndLine();
        StartLine();
        EndLine();
    }

    /// <summary>Ends the final line of a block (console: Finish).</summary>
    public void FinishLine() => EndLine();

    /// <summary>
    /// Emits the horizontal-rule line (console: a run of '─' across the available width).
    /// The rule is geometry, not text: the line carries no segments and the renderer paints
    /// one hairline across it. It spans the content area — from the composed left side to
    /// the pass width — exactly like the console's AvailableWidth. A positive
    /// <paramref name="maxWidth"/> caps the rule (the footnote separator: a short rule,
    /// not the full width); the capped width is applied against the pass width and stamped
    /// on the line, so the renderer needs no width knowledge of its own.
    /// </summary>
    public void HorizontalRule(float maxWidth = 0f)
    {
        EndLine();
        StartLine();
        _lines[^1].IsRule = true;
        if (maxWidth > 0f)
        {
            _lines[^1].RuleWidth = MathF.Min(maxWidth, _width - _lines[^1].ContentX);
        }
        EndLine();
    }

    // -- Content --------------------------------------------------------------------------

    /// <summary>
    /// Writes text: the text is split on '\n'; each terminated part is a line, laid out
    /// word by word (greedy). A word that no longer fits starts a fresh line (rebuilding
    /// the left side); a line never starts with a content word's separation space (a
    /// whitespace-only part is indentation and keeps its spaces). A prose word that
    /// still does not fit on the fresh line's content area breaks mid-word at the wrap
    /// boundary; runs marked <paramref name="preformatted"/> (pre-formatted code — the
    /// context's pre state, never the monospace family) instead overflow unsplit.
    ///
    /// The console instead writes the part as is and relies on the terminal to reflow an
    /// overflowing line — a canvas does not reflow, so the geometry backend must wrap on
    /// its own, down to the granularity the terminal reflows at (the first real
    /// difference between the backends).
    /// </summary>
    public void Write(string text, FontStyleType fontStyle, int weight, Color color, bool monospace, SharedCoreDecoration decoration = SharedCoreDecoration.None, string? href = null, bool preformatted = false)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        // While a region is open, cell content rides this op: the run is split into
        // words (the same word semantics as WritePart) and accumulated into the current
        // cell — the flush lays the table out from there.
        if (_region is { Closed: false })
        {
            WriteCellText(text, fontStyle, weight, color, monospace, decoration, href);
            return;
        }

        // Normalize every line-ending form ('\r\n', '\n' and a lone '\r' — the WinUI
        // TextBox emits bare '\r', a documented MAUI Windows quirk) onto '\n', so a
        // lone '\r' terminates the line instead of being stripped away.
        if (text.Contains('\r'))
        {
            text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        }

        var parts = text.Split('\n');
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            var terminated = i < parts.Length - 1;

            if (part.Length > 0)
            {
                WritePart(part, fontStyle, weight, color, monospace, decoration, href, preformatted);
            }
            else if (terminated)
            {
                // A blank line within the text: it still carries the composed left side
                // (an empty line with the current depth — the bar continues over it).
                StartLine();
            }

            if (terminated)
            {
                EndLine();
            }
        }
    }

    /// <summary>
    /// Stamps an inline vector icon at the cursor: its square is the body text size,
    /// the gap after it one measured space (the separation the following run would
    /// get from a text space). The icon wraps like a word — one indivisible unit.
    /// </summary>
    public void WriteIcon(InlineIconKind icon, Color color, string? href = null)
    {
        // A region's cell content: the icon is one indivisible word — its square is the
        // body text size plus one measured space of gap (the table never scales its runs).
        if (_region is { Closed: false })
        {
            var cellSize = (float)_style.TextSize;
            var cellGap = _measure(" ", FontStyleType.Normal, 0, monospace: false);
            CurrentCellOrAdd().Add(new TextSegment
            {
                Icon = icon,
                Width = cellSize + cellGap,
                Color = color,
                Href = href,
            });
            return;
        }

        StartLine();

        var size = (float)_style.TextSize;
        var gap = _measure(" ", FontStyleType.Normal, 0, monospace: false);
        var advance = (size + gap) * CurrentLineScale;
        // Painted px against the unscaled available area (see WritePart). Under a pan
        // frame the icon does not wrap either — the line ends only at '\n'.
        var wrapWidth = _width - PrefixWidth - RightInset;
        if (_panDepth == 0 && _lineHasContent && _cursorX + advance > wrapWidth)
        {
            EndLine();
            StartLine();
            _lines[^1].IsWrapContinuation = true;
        }

        _lines[^1].Segments.Add(new TextSegment
        {
            Icon = icon,
            X = _cursorX,
            Width = advance,
            Color = color,
            Href = href,
        });
        _cursorX += advance;
        _lineHasContent = true;
    }

    /// <summary>
    /// Writes an image (the facts the op carries — label, URL, '=WxH' hints). How it
    /// renders is decided here at layout time from the view-held image store:
    /// disabled (the default) — today's icon+label fallback, byte-identical; enabled
    /// with a cache miss — one placeholder segment the view's scan fetches for;
    /// enabled with a hit — the resolved bitmap at its display size, the line height
    /// grown to carry it. Table cells never fetch (their content rides the region
    /// stamp): inside an open region the image is always the fallback pair.
    /// </summary>
    public void WriteImage(string label, Color color, string href, int? width, int? height)
    {
        if (_images is not { Enabled: true } || _region is { Closed: false })
        {
            // The fallback: the icon marker plus the clickable label, as a link reads.
            WriteIcon(InlineIconKind.Picture, color, href);
            Write(label, FontStyleType.Normal, FontWeights.Normal, color, monospace: false, href: href);
            return;
        }

        if (_images.TryGet(href, out var image) && image.Width > 0 && image.Height > 0)
        {
            WriteResolvedImage(color, href, image, width, height);
        }
        else
        {
            // A degenerate bitmap (zero extent) cannot be sized: the placeholder stands.
            WritePlaceholderImage(label, color, href);
        }
    }

    /// <summary>
    /// Stamps a resolved image: one segment carrying the bitmap, sized by the
    /// '=WxH' metadata rule (Offside viewer semantics) and wrapped like a word.
    ///
    /// Sizing: both sides — contain-fit into the W×H box, aspect preserved; one
    /// side — that side fixed, the other follows the bitmap's aspect; none — fit
    /// the available width, never upscale. The line's height grows to the display
    /// height (the renderer centers the bitmap vertically in the box).
    /// </summary>
    private void WriteResolvedImage(Color color, string href, IImage image, int? width, int? height)
    {
        // The bitmap's extent in points. On Android the loader reports pixels:
        // density-normalise so the no-upscale rule compares like units (the
        // Offside viewer did exactly this). Neutral TFM: as reported.
#if ANDROID
        var density = (float)DeviceDisplay.MainDisplayInfo.Density;
        var bw = (float)image.Width / density;
        var bh = (float)image.Height / density;
#else
        var bw = (float)image.Width;
        var bh = (float)image.Height;
#endif

        var available = MathF.Max(1f, _width - PrefixWidth - RightInset);
        float dw, dh;
        if (width is > 0 && height is > 0)
        {
            var scale = MathF.Min((float)width / bw, (float)height / bh);
            dw = bw * scale;
            dh = bh * scale;
        }
        else if (width is > 0)
        {
            dw = width.Value;
            dh = dw * bh / bw;
        }
        else if (height is > 0)
        {
            dh = height.Value;
            dw = dh * bw / bh;
        }
        else
        {
            dw = MathF.Min(bw, available);
            dh = dw * bh / bw;
        }

        StartLine();

        // The image wraps like a word — one indivisible unit (the icon's rule).
        if (_panDepth == 0 && _lineHasContent && _cursorX + dw > _width - PrefixWidth - RightInset)
        {
            EndLine();
            StartLine();
            _lines[^1].IsWrapContinuation = true;
        }

        var line = _lines[^1];
        line.Height = MathF.Max(line.Height, dh);
        line.Segments.Add(new TextSegment
        {
            X = _cursorX,
            Width = dw,
            Color = color,
            Href = href,
            ImageUrl = href,
            Image = image,
            ImageHeight = dh,
        });
        _cursorX += dw;
        _lineHasContent = true;
    }

    /// <summary>
    /// Stamps a placeholder image — the store has not resolved the URL yet: one
    /// segment carrying the image facts (URL, the fallback label, the icon kind),
    /// which the renderer draws as today's icon+label unit and the view's scan
    /// fetches for. It occupies the icon's advance plus the label's measured
    /// width and wraps like the pair it stands in for.
    /// </summary>
    private void WritePlaceholderImage(string label, Color color, string href)
    {
        StartLine();

        var size = (float)_style.TextSize;
        var gap = _measure(" ", FontStyleType.Normal, 0, monospace: false);
        var iconAdvance = (size + gap) * CurrentLineScale;
        var labelAdvance = label.Length > 0
            ? _measure(label, FontStyleType.Normal, 0, monospace: false) * CurrentLineScale
            : 0f;
        var advance = iconAdvance + labelAdvance;

        if (_panDepth == 0 && _lineHasContent && _cursorX + advance > _width - PrefixWidth - RightInset)
        {
            EndLine();
            StartLine();
            _lines[^1].IsWrapContinuation = true;
        }

        _lines[^1].Segments.Add(new TextSegment
        {
            X = _cursorX,
            Width = advance,
            Color = color,
            Href = href,
            ImageUrl = href,
            Icon = InlineIconKind.Picture,
            Text = label,
            ImageLabelOffset = iconAdvance,
        });
        _cursorX += advance;
        _lineHasContent = true;
    }

    /// <summary>
    /// Emits the fenced code block's header strip line: a fixed-height line stamped as
    /// a <see cref="LayoutLine.CodeHeader"/> fact (background from the style, the strip's
    /// full width, the copy icon's rect, the language label). The recipe writes it before
    /// pushing the band frame, so the band's box starts at the first content line and the
    /// strip sits exactly above it; <paramref name="label"/> is the fence's language as
    /// written (empty = no label).
    /// </summary>
    public void WriteCodeHeader(string label = "")
    {
        EndLine();
        StartLine();
        var line = _lines[^1];
        line.Height = CodeHeaderHeight;
        line.CodeHeader = new LineHeader
        {
            X = line.ContentX,
            Height = CodeHeaderHeight,
            Background = _style.CodeBlockHeaderBackground,
            Label = string.IsNullOrEmpty(label) ? null : label,
            LabelX = line.ContentX + CodeHeaderLabelInset,
            IconX = MathF.Max(line.ContentX, _width - CodeHeaderIconSize - CodeHeaderIconMargin),
            IconY = line.Y + (CodeHeaderHeight - CodeHeaderIconSize) / 2f,
            IconSize = CodeHeaderIconSize,
        };
        EndLine();
    }

    /// <summary>
    /// Accumulates one cell run as word segments (no wrapping — the flush decides the
    /// column widths): the same word semantics as <see cref="WritePart"/> — a trailing
    /// space travels with the word — and the same line-start strip (a cell never starts
    /// with a separation space; monospace is exempt, pre semantics).
    /// </summary>
    private void WriteCellText(string text, FontStyleType fontStyle, int weight, Color color, bool monospace, SharedCoreDecoration decoration, string? href)
    {
        var cell = CurrentCellOrAdd();
        var scriptScale = (float)_style.ScriptScale;
        var start = 0;
        var len = text.Length;

        while (start < len)
        {
            if (text[start] == '\r')
            {
                start++;
                continue;
            }
            if (cell.Count == 0 && !monospace)
            {
                while (start < len && text[start] == ' ')
                {
                    start++;
                }
                if (start >= len)
                {
                    break;
                }
            }

            var wordStart = start;
            while (start < len && text[start] != ' ' && text[start] != '\r')
            {
                start++;
            }
            if (start < len && text[start] == ' ')
            {
                start++; // the trailing space travels with the word
            }

            var word = text[wordStart..start];
            var w = _measure(word, fontStyle, weight, monospace);
            if (decoration is SharedCoreDecoration.Subscript or SharedCoreDecoration.Superscript)
            {
                w *= scriptScale;
            }
            cell.Add(new TextSegment
            {
                Text = word,
                Width = w,
                FontStyle = fontStyle,
                Weight = weight,
                Color = color,
                Monospace = monospace,
                Decoration = decoration,
                Href = href,
            });
        }
    }

    /// <summary>Lays out one '\n'-free part into the line(s), word by word.</summary>
    private void WritePart(string part, FontStyleType fontStyle, int weight, Color color, bool monospace, SharedCoreDecoration decoration, string? href, bool preformatted)
    {
        StartLine();

        // While a pan frame is active the sink does not wrap at all: one source line
        // is one laid-out line at its intrinsic width (the line ends only at '\n') —
        // the over-wide content pans instead (the console relies on the terminal to
        // reflow an overflowing line; a canvas completes the contract itself).
        // WrapCode flips the interpretation: the frame stays declared (its band, inset
        // and chrome are unchanged), but its wide content wraps like prose.
        var noWrap = _panDepth > 0 && !_style.WrapCode;

        var start = 0;
        var len = part.Length;

        // A whitespace-only part is content, not separation: its spaces are
        // indentation (a raw-HTML block's leading whitespace arrives as its own
        // token) and they survive even at a fresh line's start — the line-start
        // strip below only drops a content word's separation space. Stamped as
        // one segment so the indent measures in a single pass (the measure
        // callback compensates the space advances).
        if (!_lineHasContent && part.AsSpan().TrimStart(' ').IsEmpty)
        {
            var indentWidth = _measure(part, fontStyle, weight, monospace) * CurrentLineScale;
            _lines[^1].Segments.Add(new TextSegment
            {
                Text = part,
                X = _cursorX,
                Width = indentWidth,
                FontStyle = fontStyle,
                Weight = weight,
                Color = color,
                Monospace = monospace,
                Decoration = decoration,
                Href = href,
            });
            _cursorX += indentWidth;
            _lineHasContent = true;
            return;
        }

        while (start < len)
        {
            // A line never starts with a space: a token may start with the space that
            // separates it from the previous token (e.g. ' text.' after 'example').
            // On the console that space is invisible at the line start; on screen it
            // would shift the word, so it is dropped while the line is still empty.
            // Monospace (code) runs are exempt: in code a leading space is content, not
            // separation — preformatted content keeps its indentation (pre semantics;
            // the console writes the code text verbatim).
            if (!_lineHasContent && !monospace)
            {
                while (start < len && part[start] == ' ')
                {
                    start++;
                }
                if (start >= len)
                {
                    break;
                }
            }

            // The next word: a run of non-space characters, keeping the trailing space
            // so its width is measured with the text (a standalone space measures as 0
            // in Win2D; the measure callback compensates).
            var wordStart = start;
            while (start < len && part[start] != ' ')
            {
                start++;
            }
            if (start < len)
            {
                start++; // the trailing space travels with the word
            }

            var word = part[wordStart..start];
            var w = _measure(word, fontStyle, weight, monospace);
            // Subscript/superscript runs are laid out at their painted (scaled) size so the
            // wrap stays correct (model decision — the console cannot shift; see AGENTS.md).
            if (decoration is SharedCoreDecoration.Subscript or SharedCoreDecoration.Superscript)
            {
                w *= (float)_style.ScriptScale;
            }

            // Wrap: if this word would overflow and the line already carries content,
            // start a fresh line (rebuilding the left side) first — a word that merely
            // overflowed a partially filled line moves whole; the character-level break
            // below only fires for a word that still does not fit on the fresh line's
            // empty content area. The wrap width is the pass width minus the composed
            // prefix and right inset — both view-px geometry, never scaled: the cursor
            // accumulates the word's painted advance (measured body width times the
            // line's text scale), so the comparison runs in painted px against the
            // unscaled available area. Scaling the wrap width as well would let a
            // scaled line (a heading) run past the right edge by the scale factor.
            // The word's painted advance: one number for the wrap test, the stamped
            // width, and the cursor — they must not disagree or a scaled line's words
            // overlap.
            var advance = w * CurrentLineScale;
            var wrapWidth = _width - PrefixWidth - RightInset;
            if (!noWrap && _lineHasContent && _cursorX + advance > wrapWidth)
            {
                EndLine();
                StartLine();
                // The fresh line continues the same source line (a wrap, not a break):
                // stamped so the copy collector joins it without a newline.
                _lines[^1].IsWrapContinuation = true;
            }

            // Character-level break (prose only): a word that still does not fit on the
            // fresh line's content area breaks mid-word at the wrap boundary — the
            // overflow-wrap: anywhere semantics. The console hands an overflowing line
            // to the terminal, which reflows it by breaking mid-word; a canvas does not
            // reflow, so the geometry backend completes that wrapping itself. Pre-
            // formatted content keeps the unsplit overflow — except under WrapCode,
            // where the style chose wrapping over panning for wide pre content and the
            // break completes it exactly like prose; under an unwrapped pan frame
            // nothing wraps at all — the over-wide line pans instead.
            if ((!preformatted || _style.WrapCode) && !noWrap)
            {
                var scriptScale = decoration is SharedCoreDecoration.Subscript or SharedCoreDecoration.Superscript
                    ? (float)_style.ScriptScale
                    : 1f;
                var painted = scriptScale * CurrentLineScale;

                // The trailing space is split off first and rides the final fragment:
                // a break never lands between a word's last glyph and its trailing
                // space (the space measures into the last fragment's width; the
                // overflow's tail paints no glyph either way).
                var trailing = word.Length;
                while (trailing > 0 && word[trailing - 1] == ' ')
                {
                    trailing--;
                }

                var core = word[..trailing];
                var broke = false;
                while (core.Length > 0 && _measure(core, fontStyle, weight, monospace) * painted > wrapWidth - _cursorX)
                {
                    var cut = LongestFittingPrefix(core, wrapWidth - _cursorX, fontStyle, weight, monospace, painted);
                    var fragment = core[..cut];

                    // The fragment rides the existing wrap facts: its stamped width is
                    // the measured width × the painted scales (exactly what the renderer
                    // paints), the link target rides every fragment, and the fresh line
                    // is stamped a wrap continuation — a collector joining continuations
                    // restores the unbroken source value.
                    _lines[^1].Segments.Add(new TextSegment
                    {
                        Text = fragment,
                        X = _cursorX,
                        Width = _measure(fragment, fontStyle, weight, monospace) * painted,
                        FontStyle = fontStyle,
                        Weight = weight,
                        Color = color,
                        Monospace = monospace,
                        Decoration = decoration,
                        Href = href,
                    });

                    core = core[cut..];
                    EndLine();
                    StartLine();
                    _lines[^1].IsWrapContinuation = true;
                    broke = true;
                }

                if (broke)
                {
                    // The remainder plus the trailing space ride the final fragment;
                    // re-measure so the stamped width, the cursor and the advance agree.
                    word = core + word[trailing..];
                    w = _measure(word, fontStyle, weight, monospace);
                    if (decoration is SharedCoreDecoration.Subscript or SharedCoreDecoration.Superscript)
                    {
                        w *= (float)_style.ScriptScale;
                    }

                    advance = w * CurrentLineScale;
                }
            }

            _lines[^1].Segments.Add(new TextSegment
            {
                Text = word,
                X = _cursorX,
                Width = advance,
                FontStyle = fontStyle,
                Weight = weight,
                Color = color,
                Monospace = monospace,
                Decoration = decoration,
                // Every wrapped fragment of a link keeps the target, so a click
                // hits on whichever line the label landed on.
                Href = href,
            });
            _cursorX += advance;
            _lineHasContent = true;
        }
    }

    /// <summary>
    /// The longest prefix of <paramref name="text"/> whose painted width fits
    /// <paramref name="available"/> (the measure callback's width × the run's painted
    /// scales — the same number the fragment will be stamped with). Returns at least
    /// one character: progress beats fit when even the first glyph exceeds the area
    /// (a degenerate frame) — the fragment overflows by one char instead of the break
    /// loop spinning. A split never lands between the two halves of a surrogate pair:
    /// the index backs off one UTF-16 unit (a pair straddling the very first character
    /// is the degenerate case above and splits anyway).
    /// </summary>
    private int LongestFittingPrefix(string text, float available, FontStyleType fontStyle, int weight, bool monospace, float painted)
    {
        var lo = 1;
        var hi = text.Length;
        var best = 1;
        while (lo <= hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (_measure(text[..mid], fontStyle, weight, monospace) * painted <= available)
            {
                best = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        if (best < text.Length && char.IsHighSurrogate(text[best - 1]) && char.IsLowSurrogate(text[best]))
        {
            best = Math.Max(1, best - 1);
        }

        return best;
    }
}
