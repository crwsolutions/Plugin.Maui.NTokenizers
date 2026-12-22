using Microsoft.Maui.Graphics;

namespace Plugin.Maui.NTokenizers.Internal;

using GFont = Microsoft.Maui.Graphics.Font;
using SharedCoreDecoration = Plugin.Maui.NTokenizers.Internal.SharedCore.SharedCoreDecoration;

/// <summary>
/// Paints the laid-out lines to the canvas. Only lines intersecting the viewport
/// (with one-screen overscan) are drawn. Blockquote bars are drawn as continuous
/// vertical rectangles spanning the full blockquote extent per depth level.
/// The jump-to-bottom chevron is painted when the view is not at the bottom.
/// </summary>
internal sealed class MarkdownRenderer
{
    private readonly MarkdownStyle _style;

    /// <summary>Resolves the family string for a run (monospace flag: inline code).</summary>
    private readonly Func<bool, string> _resolveFamily;
    private readonly Func<bool> _usesAndroidSystemMonospace;

    public MarkdownRenderer(MarkdownStyle style, Func<bool, string> resolveFamily, Func<bool> usesAndroidSystemMonospace)
    {
        _style = style;
        _resolveFamily = resolveFamily;
        _usesAndroidSystemMonospace = usesAndroidSystemMonospace;
    }

    /// <summary>Top padding so the first line is never clipped by the ScrollView.</summary>
    internal const float TopPadding = 8;

    /// <summary>
    /// Vertical slack (points) of a pan group's clip rectangle: the line box clips the
    /// group's content, but a few decorations legitimately paint outside it (the mark
    /// band extends below, sub/superscript shifts above) — the slack keeps them whole
    /// while the horizontal clip stays at the group's viewport edge.
    /// </summary>
    private const float PanClipSlack = 8f;

    /// <summary>
    /// Slack (points) past a pan-group line's intrinsic content edge in the text
    /// draw rect — see <see cref="DrawLimit"/>.
    /// </summary>
    private const float PanDrawSlack = 8f;

    /// <summary>
    /// Paints the document. <paramref name="panOffset"/> resolves a pan group's current
    /// horizontal offset (null = every group sits at 0); the renderer clips a pan-group
    /// line to the group's viewport and translates it by minus the offset.
    /// </summary>
    public void Paint(ICanvas canvas, IReadOnlyList<LayoutLine> lines, float viewWidth, float viewHeight, float scrollOffset, Color background, Func<int, float>? panOffset = null)
    {
        // The fill is the host view's Background — a transparent background paints
        // nothing so the host's own (e.g. colored bubble) background shows through.
        canvas.FillColor = background;
        canvas.FillRectangle(0, 0, viewWidth, viewHeight);

        var top = scrollOffset - viewHeight;
        var bottom = scrollOffset + viewHeight * 2;

        DrawFrameBands(canvas, lines, viewWidth, scrollOffset, top, bottom);
        // After the bands: the strip covers the band box's top-padding extension, so
        // the two-tone strip meets the code box flush.
        DrawCodeHeaders(canvas, lines, viewWidth, scrollOffset, top, bottom);
        DrawFrameBars(canvas, lines, scrollOffset, top, bottom);

        for (var li = 0; li < lines.Count; li++)
        {
            var line = lines[li];
            if (line.Y + line.Height < top || line.Y > bottom)
            {
                continue;
            }

            var y = line.Y + TopPadding - scrollOffset;

            // The line's top inset (the frame's first-line top padding): the content
            // paints below the gap; the line's height already carries it.
            y += line.TopInset;

            // The line's own text size: the body size times the stamped frame scale
            // (the console's bigger heading text; 1x = body). Everything below derives
            // from it — the font size, the baseline pair, the mid-line positions.
            var textSize = (float)_style.TextSize * line.Scale;

            // Mixed-font runs share one baseline per line — the semantics the console
            // reference has for free. The bounding-box overload pins each run's layout-box
            // top to y and DirectWrite puts the first-line baseline at the font's ascent,
            // so a monospace family's baseline sits lower than the body family's (measured
            // 14 px: Consolas 12.88 vs Segoe UI 15.11) and top-aligned inline code renders
            // a few pixels high. Shift the monospace runs down by the baseline difference.
            // 0 when metrics are unavailable (non-Windows or a measurement failure):
            // drawing stays top-aligned, as before.
            var bodyBaseline = DWriteTextMetrics.GetBaseline(_resolveFamily(false), textSize);
            var monoBaseline = DWriteTextMetrics.GetBaseline(_resolveFamily(true), textSize);
            var baselineShift = bodyBaseline > 0 && monoBaseline > 0 ? bodyBaseline - monoBaseline : 0f;

            // A pan-group line: clip to the group's viewport (from the line's content
            // edge to the view width) and translate by minus the view-held offset. The
            // clip applies even at offset 0 — an over-wide line must not bleed past the
            // band edge. The bands, header strips and bars are chrome: they painted
            // viewport-fixed above and stay untouched.
            var isPanGroup = line.PanGroupId > 0;
            if (isPanGroup)
            {
                canvas.SaveState();
                canvas.ClipRectangle(
                    line.ContentX,
                    line.Y + TopPadding - scrollOffset - PanClipSlack,
                    MathF.Max(1f, viewWidth - line.ContentX),
                    line.Height + 2 * PanClipSlack);
                var offset = panOffset?.Invoke(line.PanGroupId) ?? 0f;
                if (offset > 0f)
                {
                    canvas.Translate(-offset, 0f);
                }
            }

            PaintLineContent(canvas, line, li, lines, y, textSize, baselineShift, viewWidth, scrollOffset);

            if (isPanGroup)
            {
                canvas.RestoreState();
            }
        }

        var maxOffset = MathF.Max(0, ContentHeight(lines) - viewHeight);
        if (scrollOffset < maxOffset - 8)
        {
            PaintJumpToBottom(canvas, viewWidth, viewHeight);
        }
    }

    /// <summary>
    /// Paints one line's content (the stamped-fact dispatch: region, rule, markers,
    /// underlines, segments) at the already-computed box position — the pan clip/
    /// translate wraps this call, so every dispatch paints in content coordinates.
    /// </summary>
    private void PaintLineContent(ICanvas canvas, LayoutLine line, int li, IReadOnlyList<LayoutLine> lines, float y, float textSize, float baselineShift, float viewWidth, float scrollOffset)
    {
        // The content box below the line's top inset (the height already carries it).
        var contentBoxHeight = line.Height - line.TopInset;

        // The segment draw rect's right edge (see DrawLimit).
        var drawLimit = DrawLimit(line, viewWidth);

        // A region line (the table): the stamped table model is the line's whole
        // content — painted from the stamp alone, then done (same stamped-fact
        // dispatch as IsRule/CodeHeader).
        if (line.Table is not null)
        {
            DrawTable(canvas, line, y, textSize, baselineShift, viewWidth);
            return;
        }

        // A horizontal-rule line: one bar across the content area (from the
        // composed left side to the view width), as thick as a blockquote bar.
        // Drawn as a plain FillRectangle (sharp edges, no antialiasing along the
        // length) with round end-caps as small filled ellipses at each end.
        if (line.IsRule)
        {
            var ruleX = line.ContentX;
            // A capped rule (the footnote separator) carries the width the sink
            // stamped against the pass width and paints thinner than the body
            // rules; an uncapped rule (---) spans the full content area at the
            // blockquote-bar thickness, as before.
            var capped = line.RuleWidth > 0;
            var thickness = capped ? (float)_style.FootnoteRuleThickness : (float)_style.BlockquoteBarWidth;
            var ruleWidth = capped
                ? MathF.Max(thickness * 2, line.RuleWidth)
                : MathF.Max(1, viewWidth - ruleX);
            var radius = thickness / 2;
            // Center the bar in the opening between the surrounding content: the
            // nearest non-blank line above (its box bottom) and the nearest
            // non-blank line below (its box top). No offset inside the rule line's
            // own box can center it everywhere: with a blank line above (after a
            // paragraph) the balanced spot is the rule line's top, without one
            // (after a heading) it sits lower — the neighbours know. A stamped
            // content line counts as content even without segments: a region line
            // carries its table on the stamp (its Height is the table's height)
            // and a code-header strip paints from its stamp alone.
            static bool HasContent(LayoutLine l) =>
                l.Segments.Count > 0 || l.Markers.Count > 0 || l.Table is not null || l.CodeHeader is not null;
            var prevBottom = line.Y;
            for (var p = li - 1; p >= 0; p--)
            {
                var above = lines[p];
                if (above.IsRule)
                {
                    break;
                }
                if (!HasContent(above))
                {
                    continue; // blank separation line
                }
                prevBottom = above.Y + above.Height;
                break;
            }
            var nextTop = line.Y + line.Height;
            for (var n = li + 1; n < lines.Count; n++)
            {
                var below = lines[n];
                if (below.IsRule)
                {
                    break;
                }
                if (!HasContent(below))
                {
                    continue;
                }
                nextTop = below.Y;
                break;
            }
            var ruleY = (prevBottom + nextTop) / 2 + TopPadding - scrollOffset - thickness / 2;
            canvas.FillColor = _style.BlockquoteBar;
            // Straight body (inset by the cap radius so the ellipses form the ends).
            canvas.FillRectangle(ruleX + radius, ruleY, ruleWidth - thickness, thickness);
            // Round end-caps.
            canvas.FillEllipse(ruleX, ruleY, thickness, thickness);
            canvas.FillEllipse(ruleX + ruleWidth - thickness, ruleY, thickness, thickness);
            return;
        }

        // The frame's first-line markers (list markers): stamped facts of the line,
        // drawn inside the composed prefix, left of the content.
        foreach (var seg in line.Markers)
        {
            DrawTextSegment(canvas, seg, seg.X, y, contentBoxHeight, textSize, baselineShift, drawLimit);
        }

        DrawLinkUnderlines(canvas, line, y, textSize, baselineShift);

        foreach (var seg in line.Segments)
        {
            DrawTextSegment(canvas, seg, line.ContentX + seg.X, y, contentBoxHeight, textSize, baselineShift, drawLimit);
        }
    }

    /// <summary>
    /// Paints the underlines of one line: one continuous line per run of consecutive
    /// link segments (console: the link style carries Decoration.Underline). Delegates
    /// to the segment-list overload — table cells paint their underlines the same way.
    /// </summary>
    private void DrawLinkUnderlines(ICanvas canvas, LayoutLine line, float y, float textSize, float baselineShift)
        => DrawLinkUnderlines(canvas, line.Segments, line.ContentX, y, textSize, baselineShift);

    /// <summary>
    /// Paints the underlines of one run list: one continuous line per run of consecutive
    /// link segments. The run spans the fragments' stamped widths — trailing spaces
    /// included, which is exactly the point: the spaces between a link's words stay
    /// underlined instead of breaking the line into per-word dashes — and stops at the
    /// last fragment's glyphs. An icon segment (null text, drawn geometry) and an
    /// image segment break the run: a resolved bitmap is never underlined, and the
    /// placeholder's label keeps its underline via the draw path (see
    /// <see cref="DrawImageSegment"/>). The line sits just below the baseline: DWrite
    /// metrics on Windows, and on Android the native path's own cached font metrics —
    /// the placement the glyphs are drawn with (a size heuristic sits above that
    /// baseline and cuts through the glyph bottoms).
    /// </summary>
    private void DrawLinkUnderlines(ICanvas canvas, List<TextSegment> segs, float originX, float y, float textSize, float baselineShift)
    {
        var i = 0;
        while (i < segs.Count)
        {
            if (segs[i].Href is null || segs[i].Icon is not null || segs[i].ImageUrl is not null)
            {
                i++;
                continue;
            }

            var start = i;
            while (i < segs.Count && segs[i].Href is not null && segs[i].Icon is null && segs[i].ImageUrl is null)
            {
                i++;
            }

            var first = segs[start];
            var last = segs[i - 1];
            var family = _resolveFamily(first.Monospace);
            var segY = y + (first.Monospace ? baselineShift : 0);
            var underlineY = GetUnderlineY(canvas, first, segY, textSize);

            var font = new GFont(family, last.Weight, last.FontStyle);
            var lastGlyphWidth = MathF.Min(last.Width, canvas.GetStringSize(last.Text, font, textSize).Width);
            var startX = originX + first.X;
            var endX = originX + last.X + lastGlyphWidth;

            canvas.StrokeColor = first.Color;
            canvas.StrokeSize = 1;
            canvas.DrawLine(startX, underlineY, endX, underlineY);
        }
    }

    /// <summary>
    /// The underline's Y for a run: seated just below the baseline — DWrite metrics
    /// on Windows, and on Android the native path's own cached font metrics — the
    /// placement the glyphs are drawn with. A size heuristic (0.9 × em) sits above
    /// the true baseline and cuts through the glyph bottoms; GetBaseline returns the
    /// DIP baseline distance of the same cached metrics the glyphs were drawn with
    /// (the paint is sized in the canvas's native space — the conversion lives there).
    /// </summary>
    private float GetUnderlineY(ICanvas canvas, TextSegment seg, float segY, float textSize)
    {
#if ANDROID
        var family = _resolveFamily(seg.Monospace);
        return segY + AndroidText.GetBaseline(canvas, family, textSize,
            _usesAndroidSystemMonospace() && seg.Monospace, seg.Weight, seg.FontStyle) + 1;
#else
        var ascent = DWriteTextMetrics.GetBaseline(_resolveFamily(seg.Monospace), textSize);
        return ascent > 0 ? segY + ascent + 1 : segY + textSize * 0.9f;
#endif
    }

    /// <summary>
    /// Paints a stamped table region: the row backgrounds (header, zebra), the 1px grid
    /// (border-collapse — one shared line between neighbours, painted as hairline fill
    /// rects) and the wrapped cell runs through <see cref="DrawTextSegment"/> — bold,
    /// monospace, strike, sub/sup, icons and colors all work unchanged — plus one
    /// continuous link-underline run per cell line. Everything comes from the stamped
    /// model; the renderer derives no geometry of its own.
    /// </summary>
    private void DrawTable(ICanvas canvas, LayoutLine line, float y, float textSize, float baselineShift, float viewWidth)
    {
        var table = line.Table!;
        var originX = line.ContentX;
        var grid = SharedCore.TableLayoutEngine.GridLine;

        // The row backgrounds: the header row and the zebra body rows — one rect per row
        // across the table's stamped width.
        foreach (var row in table.Rows)
        {
            if (row.Cells.Count == 0)
            {
                continue;
            }
            var rowTop = row.Cells[0].Y;
            if (row.IsHeader)
            {
                canvas.FillColor = _style.TableHeaderBackground;
                canvas.FillRectangle(originX, y + rowTop, table.Width, row.Height);
            }
            else if (row.IsZebra)
            {
                canvas.FillColor = _style.TableZebraBackground;
                canvas.FillRectangle(originX, y + rowTop, table.Width, row.Height);
            }
        }

        // The 1px grid: the table's top edge, then per row its bottom line (shared with
        // the next row's top — border-collapse) and the column boundaries at its cell
        // edges plus the table's right edge (the first cell's left edge is the outer left).
        canvas.FillColor = _style.TableBorderColor;
        canvas.FillRectangle(originX, y, table.Width, grid);
        foreach (var row in table.Rows)
        {
            if (row.Cells.Count == 0)
            {
                continue;
            }
            var rowTop = row.Cells[0].Y;
            canvas.FillRectangle(originX, y + rowTop + row.Height - grid, table.Width, grid);
            foreach (var cell in row.Cells)
            {
                canvas.FillRectangle(originX + cell.X, y + rowTop, grid, row.Height);
            }
            canvas.FillRectangle(originX + table.Width - grid, y + rowTop, grid, row.Height);
        }

        // The cell text: each wrapped line's runs, then its link underlines (the same
        // continuous-run rule as the body lines), both from the stamped coordinates.
        // A region line that overflows pans like any wide content — its cells draw
        // past the viewport edge (see DrawLimit).
        var drawLimit = DrawLimit(line, viewWidth);
        foreach (var row in table.Rows)
        {
            foreach (var cell in row.Cells)
            {
                foreach (var cellLine in cell.Lines)
                {
                    var lineY = y + cellLine.Y;
                    var lineX = originX + cell.X + cellLine.X;
                    DrawLinkUnderlines(canvas, cellLine.Segments, lineX, lineY, textSize, baselineShift);
                    foreach (var seg in cellLine.Segments)
                    {
                        DrawTextSegment(canvas, seg, lineX + seg.X, lineY, cellLine.Height, textSize, baselineShift, drawLimit);
                    }
                }
            }
        }
    }

    // The picture icon's palette — the emoji's semantics (brown frame, blue sky, green
    // mountains, golden sun). Fixed constants: the icon is decoration, not styled text,
    // so it carries no MarkdownStyle property (public API is forever).
    private static readonly Color s_iconFrameColor = Color.FromArgb("#8B5E3C");
    private static readonly Color s_iconSkyColor = Color.FromArgb("#87CEEB");
    private static readonly Color s_iconSunColor = Color.FromArgb("#FFC93C");
    private static readonly Color s_iconMountainColor = Color.FromArgb("#4E8F3A");

    /// <summary>
    /// Draws one image segment: a resolved bitmap centered vertically in the line
    /// box (the line's height grew to carry it), or — the placeholder — the icon
    /// plus the fallback label drawn as today's unit, with the label's underline
    /// seated on the baseline here (the shared underline walk skips image segments:
    /// a resolved bitmap is never underlined, and the placeholder's single segment
    /// is not a link run).
    /// </summary>
    private void DrawImageSegment(ICanvas canvas, TextSegment seg, float x, float y, float lineHeight, float textSize, float drawLimit)
    {
        if (seg.Image is { } bitmap)
        {
            canvas.DrawImage(bitmap, x, y + (lineHeight - seg.ImageHeight) / 2f, seg.Width, seg.ImageHeight);
            return;
        }

        DrawInlineIcon(canvas, seg.Icon ?? InlineIconKind.Picture, x, y, lineHeight, textSize);
        if (seg.Text.Length == 0)
        {
            return;
        }

        // The label at its stamped offset (the icon's painted square plus gap).
        var labelX = x + seg.ImageLabelOffset;
        var boxHeight = MathF.Max(lineHeight, textSize * 1.4f);
        var family = _resolveFamily(false);
        canvas.FontColor = seg.Color;
        canvas.FontSize = textSize;
        canvas.Font = new GFont(family, seg.Weight, seg.FontStyle);
#if ANDROID
        if (!AndroidText.TryDraw(canvas, seg.Text, labelX, y, textSize, family, false, seg.Weight, seg.FontStyle, seg.Color))
        {
            canvas.DrawString(seg.Text, labelX, y, MathF.Max(1, drawLimit - labelX), boxHeight, HorizontalAlignment.Left, VerticalAlignment.Top);
        }
#else
        canvas.DrawString(seg.Text, labelX, y, MathF.Max(1, drawLimit - labelX), boxHeight, HorizontalAlignment.Left, VerticalAlignment.Top);
#endif

        // The label's underline, seated on the baseline like a link run's.
        var glyphWidth = canvas.GetStringSize(seg.Text, new GFont(family, seg.Weight, seg.FontStyle), textSize).Width;
        var underlineY = GetUnderlineY(canvas, seg, y, textSize);
        canvas.StrokeColor = seg.Color;
        canvas.StrokeSize = 1;
        canvas.DrawLine(labelX, underlineY, labelX + glyphWidth, underlineY);
    }

    /// <summary>
    /// Draws an inline vector icon: the stamped square (the body text size, scaled with
    /// the line) in the line box, in the icon's own palette. The geometry is the
    /// renderer's own — no font, no emoji fallback — so the marker renders identically
    /// under every body font.
    /// </summary>
    private void DrawInlineIcon(ICanvas canvas, InlineIconKind icon, float x, float y, float lineHeight, float size)
    {
        // 2 px below the line-box center: centered on the box the icon reads high
        // against the text; the drop aligns it optically (Colin, 2026-12-07).
        var iconY = y + (lineHeight - size) / 2 + 2;

        switch (icon)
        {
            case InlineIconKind.Picture:
                // The sky inside the frame (inset so the frame stroke covers its edge).
                canvas.FillColor = s_iconSkyColor;
                canvas.FillRectangle(x + 1, iconY + 1, size - 2, size - 2);
                // The sun.
                canvas.FillColor = s_iconSunColor;
                canvas.FillEllipse(x + size * 0.58f, iconY + size * 0.16f, size * 0.17f, size * 0.17f);
                // The mountains.
                canvas.StrokeColor = s_iconMountainColor;
                canvas.StrokeSize = 1.4f;
                var mountains = new PathF()
                    .MoveTo(x + size * 0.10f, iconY + size * 0.80f)
                    .LineTo(x + size * 0.38f, iconY + size * 0.38f)
                    .LineTo(x + size * 0.56f, iconY + size * 0.64f)
                    .LineTo(x + size * 0.70f, iconY + size * 0.48f)
                    .LineTo(x + size * 0.90f, iconY + size * 0.80f);
                canvas.DrawPath(mountains);
                // The frame, on top so its stroke covers the sky's raw edge.
                canvas.StrokeColor = s_iconFrameColor;
                canvas.StrokeSize = 1.4f;
                canvas.DrawRectangle(x, iconY, size, size);
                break;
        }
    }

    /// <summary>
    /// The right edge a segment's text draw rect may span. An ordinary line stops at
    /// the viewport; a pan-group line reaches its intrinsic content edge instead.
    /// The bounding-box <c>DrawString</c> overload clips the glyph layout to the rect
    /// (Win2D: <c>CanvasTextLayout</c> with <c>CanvasDrawTextOptions.Clip</c>), and a
    /// pan line's content stamped past the viewport pans back into view — a
    /// viewport-sized rect would clip the revealed glyphs away. The slack absorbs
    /// sub-pixel drift between the stamped measurement and the draw-time layout;
    /// the viewport clip still bounds what is visible.
    /// </summary>
    private static float DrawLimit(LayoutLine line, float viewWidth)
        => line.PanGroupId > 0
            ? MathF.Max(viewWidth, line.PanIntrinsicWidth + PanDrawSlack)
            : viewWidth;

    /// <summary>
    /// Draws one text segment at its absolute X: the run's decoration (mark band,
    /// sub/sup shift, strike line) and font handling, shared by content segments and
    /// frame markers. <paramref name="drawLimit"/> is the rect's right edge — the
    /// viewport for ordinary lines, the intrinsic content edge for pan-group lines
    /// (see <see cref="DrawLimit"/>).
    /// </summary>
    private void DrawTextSegment(ICanvas canvas, TextSegment seg, float x, float y, float lineHeight, float textSize, float baselineShift, float drawLimit)
    {
        // An image segment: the resolved bitmap, or — while the store has not
        // resolved it — today's icon+label unit as one stamped segment.
        if (seg.ImageUrl is not null)
        {
            DrawImageSegment(canvas, seg, x, y, lineHeight, textSize, drawLimit);
            return;
        }

        // An icon segment: draw the vector geometry, never text or an underline.
        if (seg.Icon is { } icon)
        {
            DrawInlineIcon(canvas, icon, x, y, lineHeight, textSize);
            return;
        }

        // A marked run (==mark==): a highlight band behind the glyphs. The console
        // renders marked text as a yellow foreground on a terminal; on this light
        // theme it is a band with the default text color (the HTML <mark> semantics).
        // The band extends 6px below the text for visual breathing room.
        if (seg.Decoration == SharedCoreDecoration.MarkedText)
        {
            canvas.FillColor = _style.MarkHighlightColor;
            canvas.FillRectangle(x - 1, y, seg.Width + 2, textSize + 6);
        }

        // Subscript/superscript: a smaller run shifted off the body baseline (model
        // decision — no MAUI canvas backend renders the attributed-text sub/sup
        // attributes; W2DCanvas.DrawText is unimplemented). The shift uses DWrite
        // metrics to align baselines properly, then adds pixel offsets for visual tuning.
        var segY = y;
        var fontSize = textSize;
        if (seg.Decoration is SharedCoreDecoration.Subscript or SharedCoreDecoration.Superscript)
        {
            fontSize = textSize * (float)_style.ScriptScale;
            var family = _resolveFamily(seg.Monospace);
            var bodyAscent = DWriteTextMetrics.GetBaseline(family, textSize);
            var smallAscent = DWriteTextMetrics.GetBaseline(family, fontSize);

            if (bodyAscent > 0 && smallAscent > 0)
            {
                // Align the small run's baseline with the body baseline, then shift.
                var alignedY = y + bodyAscent - smallAscent;
                segY = seg.Decoration == SharedCoreDecoration.Subscript
                    ? alignedY + 2   // subscript: 2px below aligned position
                    : alignedY - 6;  // superscript: 6px above aligned position
            }
            else
            {
                // Fallback without DWrite metrics: use the ratio-based shift.
                var shift = textSize * (float)_style.ScriptShiftRatio;
                segY = seg.Decoration == SharedCoreDecoration.Subscript
                    ? y + shift
                    : y - shift;
            }
        }

        // The bounding-box overload pins the line box top to y on every
        // platform (the bare DrawString overloads position relative to a
        // FontSize band on Win2D, which shifts the glyphs upward). Monospace runs
        // draw baselineShift lower so their baseline matches the body run's.
        if (seg.Monospace && seg.Decoration == SharedCoreDecoration.None)
        {
            segY += baselineShift;
        }
        // For sub/superscript, use the run's own font size as the box height so the
        // baseline lands correctly; for body runs, the line's own box — but never less
        // than the run's natural line height (DWrite ~1.4x em): a font larger than the
        // box (a scaled heading line) makes Win2D render the run doubled and overlapping
        // the next line. Top alignment pins the text at y either way, so the headroom
        // is free.
        var boxHeight = seg.Decoration is SharedCoreDecoration.Subscript or SharedCoreDecoration.Superscript
            ? fontSize * 1.3f  // a bit of breathing room above/below the glyphs
            : MathF.Max(lineHeight, fontSize * 1.4f);
#if ANDROID
        // Every run draws through the native path (see AndroidText); the canvas path is the
        // fallback when no platform canvas is available.
        var drawFamily = _resolveFamily(seg.Monospace);
        if (!AndroidText.TryDraw(canvas, seg.Text, x, segY, fontSize, drawFamily,
                _usesAndroidSystemMonospace() && seg.Monospace, seg.Weight, seg.FontStyle, seg.Color))
        {
            canvas.FontColor = seg.Color;
            canvas.FontSize = fontSize;
            canvas.Font = new GFont(drawFamily, seg.Weight, seg.FontStyle);
            canvas.DrawString(seg.Text, x, segY, MathF.Max(1, drawLimit - x), boxHeight, HorizontalAlignment.Left, VerticalAlignment.Top);
        }
#else
        canvas.FontColor = seg.Color;
        canvas.FontSize = fontSize;
        canvas.Font = new GFont(_resolveFamily(seg.Monospace), seg.Weight, seg.FontStyle);
        canvas.DrawString(seg.Text, x, segY, MathF.Max(1, drawLimit - x), boxHeight, HorizontalAlignment.Left, VerticalAlignment.Top);
#endif

        // A strikethrough line through the run (console: Decoration.Strikethrough).
        // The segment width includes the word's own trailing space, so consecutive
        // words' strikes connect — the console draws the decoration over the whole
        // styled text. Positioned at mid-x-height from the platform's font metrics
        // (DWrite on Windows; the native draw path's cached metrics on Android).
        if (seg.Decoration == SharedCoreDecoration.Strikethrough)
        {
            var family = _resolveFamily(seg.Monospace);
            float strikeY;
#if ANDROID
            // Seat the strike on the native baseline, the same cached metrics the glyphs
            // were drawn with (GetBaseline returns the DIP baseline distance) — mirroring
            // the link underline. The 0.4 × em fallback would sit in the upper third of
            // the lowercase glyphs instead of through their middle.
            var baseline = AndroidText.GetBaseline(canvas, family, fontSize,
                _usesAndroidSystemMonospace() && seg.Monospace, seg.Weight, seg.FontStyle);
            // Strike at approximately mid-x-height: baseline - quarter of em size.
            // For most fonts, x-height is ~0.5 of em size, so mid-x ≈ baseline - 0.25*em.
            strikeY = segY + baseline - fontSize * 0.25f;
#else
            var ascent = DWriteTextMetrics.GetBaseline(family, fontSize);
            strikeY = ascent > 0 ? segY + ascent - fontSize * 0.25f : segY + fontSize * 0.4f;
#endif
            canvas.StrokeColor = seg.Color;
            canvas.StrokeSize = 1;
            canvas.DrawLine(x, strikeY, x + seg.Width, strikeY);
        }

        // The link underline is no longer per segment: DrawLinkUnderlines paints one
        // continuous line per run of link segments (the spaces between the link's words
        // stay underlined), before the segments are drawn.
    }

    /// <summary>
    /// The vertical breathing room (points) a band's rectangles extend beyond the
    /// first/last line of their run — the box otherwise hugs the line boxes exactly
    /// (the blockquote-bar model), which leaves the content touching the box edges.
    /// It shares the separating blank line with the next box's own extension (the
    /// gap between two containers is one line height minus twice this value), so it
    /// stays below half the line height.
    /// </summary>
    private const float BandPadding = 6f;

    /// <summary>
    /// Draws the background bands stamped by the band-declaring frames. For each band
    /// level, one box per contiguous run of lines carrying a band at that level: the
    /// light background across the remaining width plus the accent bar at the band's
    /// left edge — straight-edged rectangles, no rounded corners (a model decision,
    /// see AGENTS.md). An inner band's run sits inside its parent's, so nested bands
    /// compose; the bands paint before the frame bars, so a bar over a band stays on top.
    /// </summary>
    private void DrawFrameBands(ICanvas canvas, IReadOnlyList<LayoutLine> lines, float viewWidth, float scrollOffset, float top, float bottom)
    {
        if (lines.Count == 0)
        {
            return;
        }

        var maxBands = 0;
        foreach (var line in lines)
        {
            if (line.Bands.Count > maxBands)
            {
                maxBands = line.Bands.Count;
            }
        }

        var barThickness = (float)_style.BlockquoteBarWidth;

        for (var d = 0; d < maxBands; d++)
        {
            var i = 0;
            while (i < lines.Count)
            {
                if (lines[i].Bands.Count <= d)
                {
                    i++;
                    continue;
                }

                // A contiguous run of lines with a band at this level: one box.
                var firstLine = lines[i];
                var lastLine = firstLine;
                var j = i + 1;
                while (j < lines.Count && lines[j].Bands.Count > d)
                {
                    lastLine = lines[j];
                    j++;
                }
                i = j;

                var band = firstLine.Bands[d];
                var boxTop = firstLine.Y - BandPadding + TopPadding - scrollOffset;
                var boxBottom = lastLine.Y + lastLine.Height + BandPadding + TopPadding - scrollOffset;

                // Cull.
                if (boxBottom < top - scrollOffset || boxTop > bottom - scrollOffset)
                {
                    continue;
                }

                canvas.FillColor = band.Background;
                canvas.FillRectangle(band.X, boxTop, viewWidth - band.X, boxBottom - boxTop);
                canvas.FillColor = band.Accent;
                canvas.FillRectangle(band.X, boxTop, barThickness, boxBottom - boxTop);
            }
        }
    }

    /// <summary>
    /// Draws the fenced code blocks' header strips: the stamped rectangle (background
    /// from the stamp, full band width, fixed height) with the language label
    /// left-aligned and the copy button at its right edge — stamped facts, the
    /// renderer derives no geometry of its own.
    /// </summary>
    private void DrawCodeHeaders(ICanvas canvas, IReadOnlyList<LayoutLine> lines, float viewWidth, float scrollOffset, float top, float bottom)
    {
        foreach (var line in lines)
        {
            if (line.CodeHeader is not { } header)
            {
                continue;
            }

            var y = line.Y + TopPadding - scrollOffset;
            if (y + header.Height < top - scrollOffset || y > bottom - scrollOffset)
            {
                continue;
            }

            canvas.FillColor = header.Background;
            canvas.FillRectangle(header.X, y, MathF.Max(1f, viewWidth - header.X), header.Height);

            // The language label: the body font at body size, left-aligned at its
            // stamped X and vertically centered — the bounding-box overload pins the
            // strip's box and the platform centers the glyphs in it.
            if (header.Label is { Length: > 0 } label)
            {
                canvas.FontColor = s_codeHeaderColor;
                canvas.FontSize = (float)_style.TextSize;
                canvas.Font = new GFont(_resolveFamily(false), FontWeights.Normal, FontStyleType.Normal);
                canvas.DrawString(label, header.LabelX, y, MathF.Max(1f, viewWidth - header.LabelX), header.Height, HorizontalAlignment.Left, VerticalAlignment.Center);
            }

            DrawCopyIcon(canvas, header, header.IconY + TopPadding - scrollOffset);
        }
    }

    // The header strip's palette — GitHub's muted foreground gray, shared by the
    // copy icon and the language label. Fixed constants: like the picture icon,
    // it is decoration, not styled text, so it carries no MarkdownStyle property
    // (public API is forever).
    private static readonly Color s_codeHeaderColor = Color.FromArgb("#57606A");

    /// <summary>
    /// Draws the copy button's vector icon at the sink-stamped rect: two overlapping
    /// rounded "pages" — the back page stroked, the front page filled with the strip's
    /// background (hiding the back page's edge under it) and stroked. Geometry only,
    /// like the picture icon: no font, no glyph.
    /// </summary>
    private void DrawCopyIcon(ICanvas canvas, LineHeader header, float y)
    {
        var s = header.IconSize;
        var x = header.IconX;
        var page = s * 0.66f;      // one page's edge
        var offset = s - page;     // the front page's diagonal offset
        const float radius = 1.5f;

        // Back page (top-left): stroke only.
        canvas.StrokeColor = s_codeHeaderColor;
        canvas.StrokeSize = 1.2f;
        canvas.DrawRoundedRectangle(x + 0.6f, y + 0.6f, page, page, radius);

        // Front page (bottom-right): filled with the strip's background, then stroked.
        var frontX = x + offset;
        var frontY = y + offset;
        canvas.FillColor = header.Background;
        canvas.FillRoundedRectangle(frontX, frontY, page, page, radius);
        canvas.StrokeColor = s_codeHeaderColor;
        canvas.DrawRoundedRectangle(frontX, frontY, page, page, radius);
    }

    /// <summary>
    /// Draws the frame bars. For each depth level d, one bar is painted per contiguous
    /// run of lines with BarDepth >= d — not one bar spanning the whole document:
    /// sibling blocks (separated by lower-depth lines, e.g. two blockquotes with a
    /// section between them) each get their own extent. This produces a continuous
    /// outer bar for the full extent of a single block and a shorter inner bar for
    /// nested blocks (the console model: the console paints the bar per line, so
    /// separated quotes get separated bars for free).
    /// </summary>
    private void DrawFrameBars(ICanvas canvas, IReadOnlyList<LayoutLine> lines, float scrollOffset, float top, float bottom)
    {
        if (lines.Count == 0)
        {
            return;
        }

        var maxDepth = 0;
        foreach (var line in lines)
        {
            if (line.BarDepth > maxDepth)
            {
                maxDepth = line.BarDepth;
            }
        }

        // The bar spans exactly the line boxes: from the top of the first line of a
        // run to the bottom of its last line.
        var lineH = (float)(_style.TextSize + _style.LineSpacing);
        var barThickness = (float)_style.BlockquoteBarWidth;
        var barRadius = barThickness / 2;

        for (var d = 1; d <= maxDepth; d++)
        {
            var i = 0;
            while (i < lines.Count)
            {
                if (lines[i].BarDepth < d)
                {
                    i++;
                    continue;
                }

                // A contiguous run of depth >= d lines: one bar.
                var firstY = lines[i].Y;
                var lastLineY = lines[i].Y;
                var j = i + 1;
                while (j < lines.Count && lines[j].BarDepth >= d)
                {
                    lastLineY = lines[j].Y;
                    j++;
                }
                i = j;

                var barTop = firstY + TopPadding - scrollOffset;
                var barBottom = lastLineY + lineH + TopPadding - scrollOffset;

                // Cull.
                if (barBottom < top - scrollOffset || barTop > bottom - scrollOffset)
                {
                    continue;
                }

                // Rounded ends via FillRoundedRectangle (radius = half the thickness).
                var barX = ContentX(d - 1);
                canvas.FillColor = _style.BlockquoteBar;
                canvas.FillRoundedRectangle(barX, barTop, barThickness, barBottom - barTop, barRadius);
            }
        }
    }

    private float ContentX(int depth) => depth * (float)(_style.BlockquoteIndent + _style.BlockquoteBarWidth + _style.BlockquotePadding);

    private static float ContentHeight(IReadOnlyList<LayoutLine> lines) =>
        lines.Count == 0 ? 0 : lines[^1].Y + lines[^1].Height;

    private void PaintJumpToBottom(ICanvas canvas, float viewWidth, float viewHeight)
    {
        const float size = 32;
        var x = viewWidth - size - 8;
        var y = viewHeight - size - 8;

        canvas.FillColor = new Color(0, 0, 0, 128);
        canvas.FillRoundedRectangle(x, y, size, size, 8);

        var cx = x + size / 2;
        var cy = y + size / 2;
        var chevron = new PathF()
            .MoveTo(cx - 6, cy - 3)
            .LineTo(cx, cy + 3)
            .LineTo(cx + 6, cy - 3);
        canvas.StrokeColor = Colors.White;
        canvas.StrokeSize = 2;
        canvas.DrawPath(chevron);
    }
}
