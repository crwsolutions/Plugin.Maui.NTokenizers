using NTokenizers.Markdown.Metadata;

namespace Plugin.Maui.NTokenizers.Internal.SharedCore;

using GColors = Microsoft.Maui.Graphics;

// The internal layout model — aliased: Microsoft.Maui.Graphics has its own TextSegment type.
using TextSegment = Plugin.Maui.NTokenizers.Internal.TextSegment;

/// <summary>
/// The table layout engine: turns the table region's accumulated cell runs (rows → cells
/// → stamped word segments, measured at body size) into the stamped <see cref="TableLayout"/>
/// the renderer paints. Runs once per drain batch (the sink flushes) and once per layout
/// pass — as cells arrive, widths and wraps change and the whole table re-flows from its
/// origin; that churn is the requested live-growth behavior.
///
/// The algorithm (Colin's decisions — content-sized columns, ToHtml chrome):
/// the column count is the max cells seen in any row (ragged rows pad with empty cells,
/// a wider row grows the table); a column's natural width is its widest cell's words plus
/// the horizontal padding; if the total fits the available width the columns keep it (no
/// stretching), and on overflow they shrink toward a floor — the widest single word plus
/// the padding — pinning the columns already at theirs, with a word wider than its floor
/// overflowing unsplit (the table's own rule — the sink's mid-word prose break is out of
/// the cell's scope, and horizontal scrolling for both is spoork A); each cell then wraps greedily
/// word-by-word at its column's inner width, and the column's alignment (Left/Center/
/// Right, default Left) offsets each wrapped line — centered/right lines measured on
/// glyph extent, the last word's trailing space excluded, or centered text sits visibly
/// off. Row 0 is the header: its runs take the bold weight (re-measured so the geometry
/// agrees) and the header background; the zebra body rows are every second body row (the
/// ToHtml <c>tr:nth-child(even)</c> within the tbody). The engine measures — only the
/// layout pass knows the font metrics — which is why the table geometry lives here and
/// not in the block recipe (the same rule as the list's fixed gutter cell).
/// </summary>
internal static class TableLayoutEngine
{
    /// <summary>The grid's line width (points) — border-collapse: one shared line between neighbours.</summary>
    internal const float GridLine = 1f;

    /// <summary>
    /// Lays the accumulated table out. <paramref name="rows"/> is rows → cells → word
    /// segments: the segments carry their stamped style and body-size width, and the
    /// engine re-stamps their X (within the wrapped line) and, for the header, their
    /// bold weight — idempotent stamps, safe across repeated flushes.
    /// <paramref name="alignments"/> is the per-column alignment (null or shorter than
    /// the column count: the rest are left). <paramref name="availableWidth"/> is the
    /// content area the table may use (pass width minus the composed prefix).
    /// </summary>
    internal static TableLayout Layout(
        IReadOnlyList<IReadOnlyList<IReadOnlyList<TextSegment>>> rows,
        IReadOnlyList<Justify>? alignments,
        MarkdownStyle style,
        SharedCoreSink.MeasureWidthFunc measure,
        float availableWidth)
    {
        var table = new TableLayout();
        if (rows.Count == 0)
        {
            return table;
        }

        var columnCount = 0;
        foreach (var row in rows)
        {
            columnCount = Math.Max(columnCount, row.Count);
        }
        if (columnCount == 0)
        {
            return table;
        }

        var paddingX = (float)style.TableCellPaddingX;
        var paddingY = (float)style.TableCellPaddingY;
        var lineHeight = (float)(style.TextSize + style.LineSpacing);
        var scriptScale = (float)style.ScriptScale;

        // The header's bold stamp (model decision — consistent with the heading-bold
        // decision): row 0's runs take the bold weight unless already bold, re-measured
        // so the stamped widths agree with the painted glyphs.
        foreach (var cell in rows[0])
        {
            foreach (var seg in cell)
            {
                if (seg.Icon is not null || seg.Weight >= GColors.FontWeights.Bold)
                {
                    continue;
                }
                seg.Weight = GColors.FontWeights.Bold;
                seg.Width = MeasuredWidth(seg, measure, scriptScale);
            }
        }

        // Column widths: natural = the widest cell's words + the padding; the floor
        // (the shrink target) = the widest single word + the padding.
        var natural = new float[columnCount];
        var floor = new float[columnCount];
        foreach (var row in rows)
        {
            for (var c = 0; c < row.Count; c++)
            {
                var cellWidth = 2 * paddingX;
                var widestWord = 0f;
                foreach (var seg in row[c])
                {
                    cellWidth += seg.Width;
                    widestWord = Math.Max(widestWord, seg.Width);
                }
                natural[c] = Math.Max(natural[c], cellWidth);
                floor[c] = Math.Max(floor[c], widestWord + 2 * paddingX);
            }
        }

        var widths = (float[])natural.Clone();

        // Content-sized: shrink only on overflow — proportionally toward the floors,
        // pinning the columns already at theirs and re-spreading the excess among the
        // rest (a word wider than its floor overflows unsplit; the table may then
        // exceed the content width in that pathological case only).
        var total = widths.Sum();
        for (var pass = 0; pass < 4 && total > availableWidth; pass++)
        {
            var excess = total - availableWidth;
            var headroom = 0f;
            for (var c = 0; c < columnCount; c++)
            {
                headroom += MathF.Max(0, widths[c] - floor[c]);
            }
            if (headroom <= 0)
            {
                break; // every column is at its floor: the rest overflows by design
            }
            var factor = MathF.Min(1f, excess / headroom);
            for (var c = 0; c < columnCount; c++)
            {
                widths[c] -= MathF.Max(0, widths[c] - floor[c]) * factor;
            }
            total = widths.Sum();
        }

        // Wrap, align and stamp — the rows stack from the table's origin down.
        var y = 0f;
        var x = 0f;
        for (var r = 0; r < rows.Count; r++)
        {
            var isHeader = r == 0;
            // Zebra: every second body row — r counts all rows (0 = header), so the even
            // r (2, 4, …) are the tbody's 2nd/4th child rows: ToHtml's tr:nth-child(even).
            var isZebra = !isHeader && r % 2 == 0;

            var rowLayout = new TableRowLayout { IsHeader = isHeader, IsZebra = isZebra };
            x = 0f;
            var maxLines = 1;

            for (var c = 0; c < columnCount; c++)
            {
                var segments = c < rows[r].Count ? rows[r][c] : Array.Empty<TextSegment>();
                var innerWidth = MathF.Max(1f, widths[c] - 2 * paddingX);

                // Greedy word wrap at the column's inner width: a trailing space travels
                // with its word; a word wider than the inner width overflows unsplit.
                var cell = new TableCellLayout { X = x, Y = y, Width = widths[c] };
                var line = new TableCellLineLayout();
                var cursor = 0f;
                foreach (var seg in segments)
                {
                    if (line.Segments.Count > 0 && cursor + seg.Width > innerWidth)
                    {
                        cell.Lines.Add(line);
                        line = new TableCellLineLayout();
                        cursor = 0f;
                    }
                    seg.X = cursor;
                    line.Segments.Add(seg);
                    cursor += seg.Width;
                }
                if (line.Segments.Count > 0)
                {
                    cell.Lines.Add(line);
                }

                // The column's alignment (null or out of range: left). The offset is
                // measured on glyph extent — the last word's trailing space excluded,
                // or centered/right-aligned text sits visibly off-center.
                var justify = c < (alignments?.Count ?? 0) ? alignments![c] : Justify.Left;
                var lineY = y + paddingY;
                foreach (var wrapped in cell.Lines)
                {
                    wrapped.Width = 0;
                    foreach (var seg in wrapped.Segments)
                    {
                        wrapped.Width += seg.Width;
                    }
                    var glyphWidth = GlyphWidth(wrapped, measure, scriptScale);
                    wrapped.X = justify switch
                    {
                        Justify.Center => paddingX + MathF.Max(0, innerWidth - glyphWidth) / 2,
                        Justify.Right => paddingX + MathF.Max(0, innerWidth - glyphWidth),
                        _ => paddingX,
                    };
                    wrapped.Y = lineY;
                    wrapped.Height = lineHeight;
                    lineY += lineHeight;
                }

                maxLines = Math.Max(maxLines, cell.Lines.Count);
                rowLayout.Cells.Add(cell);
                x += widths[c];
            }

            rowLayout.Height = maxLines * lineHeight + 2 * paddingY + GridLine;
            foreach (var cell in rowLayout.Cells)
            {
                cell.Height = rowLayout.Height;
            }
            table.Rows.Add(rowLayout);
            y += rowLayout.Height;
        }

        table.Width = x;
        table.Height = y;
        return table;
    }

    /// <summary>The word's measured width in its own style (script runs at their painted size).</summary>
    private static float MeasuredWidth(TextSegment seg, SharedCoreSink.MeasureWidthFunc measure, float scriptScale)
    {
        var w = measure(seg.Text, seg.FontStyle, seg.Weight, seg.Monospace);
        if (seg.Decoration is SharedCoreDecoration.Subscript or SharedCoreDecoration.Superscript)
        {
            w *= scriptScale;
        }
        return w;
    }

    /// <summary>
    /// The line's glyph extent: the stamped widths up to the last segment with ink, minus
    /// that segment's trailing space advance. Trailing space-only segments carry no ink —
    /// a cell keeps every source padding space as its own segment ('code' followed by
    /// three spaces is ['code', ' ', ' ', ' ']) — so they must not offset the alignment:
    /// measuring on the raw line width would make the line start at the alignment edge.
    /// An icon segment ends the extent on its stamped square — no text to trim.
    /// </summary>
    private static float GlyphWidth(TableCellLineLayout line, SharedCoreSink.MeasureWidthFunc measure, float scriptScale)
    {
        if (line.Segments.Count == 0)
        {
            return 0;
        }

        // The last segment that paints something (a word or an icon); the space-only
        // segments after it are invisible and do not extend the glyph extent.
        var lastInk = -1;
        for (var i = line.Segments.Count - 1; i >= 0; i--)
        {
            var seg = line.Segments[i];
            if (seg.Icon is not null || seg.Text.TrimEnd(' ').Length > 0)
            {
                lastInk = i;
                break;
            }
        }
        if (lastInk < 0)
        {
            return 0; // the line is spaces only — nothing to align
        }

        var width = 0f;
        for (var i = 0; i <= lastInk; i++)
        {
            width += line.Segments[i].Width;
        }
        var last = line.Segments[lastInk];
        if (last.Icon is not null)
        {
            return width;
        }
        var trimmed = last.Text.TrimEnd(' ');
        if (trimmed.Length == 0)
        {
            return 0;
        }
        var trailing = measure(last.Text, last.FontStyle, last.Weight, last.Monospace)
                   - measure(trimmed, last.FontStyle, last.Weight, last.Monospace);
        if (last.Decoration is SharedCoreDecoration.Subscript or SharedCoreDecoration.Superscript)
        {
            trailing *= scriptScale;
        }
        return MathF.Max(0, width - trailing);
    }
}