using Microsoft.Maui.Graphics;

namespace Plugin.Maui.NTokenizers.Internal;

using GFont = Microsoft.Maui.Graphics.Font;

/// <summary>
/// Paints the laid-out lines to the canvas. Only lines intersecting the viewport
/// (with one-screen overscan) are drawn. Blockquote bars are drawn as continuous
/// vertical rectangles spanning the full blockquote extent per depth level.
/// The jump-to-bottom chevron is painted when the view is not at the bottom.
/// </summary>
internal sealed class MarkdownRenderer
{
    private readonly MarkdownStyle style;

    /// <summary>Resolves the family string for a run (monospace flag: inline code).</summary>
    private readonly Func<bool, string> resolveFamily;

    public MarkdownRenderer(MarkdownStyle style, Func<bool, string> resolveFamily)
    {
        this.style = style;
        this.resolveFamily = resolveFamily;
    }

    /// <summary>Top padding so the first line is never clipped by the ScrollView.</summary>
    internal const float TopPadding = 8;

    public void Paint(ICanvas canvas, IReadOnlyList<LayoutLine> lines, float viewWidth, float viewHeight, float scrollOffset)
    {
        canvas.FillColor = Colors.White;
        canvas.FillRectangle(0, 0, viewWidth, viewHeight);

        float top = scrollOffset - viewHeight;
        float bottom = scrollOffset + viewHeight * 2;

        DrawBlockquoteBars(canvas, lines, scrollOffset, top, bottom);

        float lineHeight = (float)(style.TextSize + style.LineSpacing);

        foreach (var line in lines)
        {
            if (line.Y + line.Height < top || line.Y > bottom)
            {
                continue;
            }

            float y = line.Y + TopPadding - scrollOffset;

            foreach (var seg in line.Segments)
            {
                float x = line.ContentX + seg.X;
                canvas.FontColor = seg.Color;
                canvas.FontSize = (float)style.TextSize;
                canvas.Font = new GFont(resolveFamily(seg.Monospace), seg.Weight, seg.FontStyle);
                // The bounding-box overload pins the line box top to y on every
                // platform (the bare DrawString overloads position relative to a
                // FontSize band on Win2D, which shifts the glyphs upward).
                canvas.DrawString(seg.Text, x, y, MathF.Max(1, viewWidth - x), lineHeight, HorizontalAlignment.Left, VerticalAlignment.Top);
            }
        }

        float maxOffset = MathF.Max(0, ContentHeight(lines) - viewHeight);
        if (scrollOffset < maxOffset - 8)
        {
            PaintJumpToBottom(canvas, viewWidth, viewHeight);
        }
    }

    /// <summary>
    /// Draws blockquote bars. For each depth level d, the bar spans from the first
    /// line with BlockquoteDepth >= d to the last such line. This produces a
    /// continuous outer bar for the full blockquote extent and a shorter inner bar
    /// for nested blockquotes.
    /// </summary>
    private void DrawBlockquoteBars(ICanvas canvas, IReadOnlyList<LayoutLine> lines, float scrollOffset, float top, float bottom)
    {
        if (lines.Count == 0)
        {
            return;
        }

        int maxDepth = 0;
        foreach (var line in lines)
        {
            if (line.BlockquoteDepth > maxDepth)
            {
                maxDepth = line.BlockquoteDepth;
            }
        }

        for (int d = 1; d <= maxDepth; d++)
        {
            // Find the first and last line with depth >= d.
            float firstY = 0;
            float lastLineY = 0;
            bool found = false;

            foreach (var line in lines)
            {
                if (line.BlockquoteDepth >= d)
                {
                    if (!found)
                    {
                        firstY = line.Y;
                        found = true;
                    }
                    lastLineY = line.Y;
                }
            }

            if (!found)
            {
                continue;
            }

            // The bar spans exactly the line boxes: from the top of the
            // first line to the bottom of the last line.
            float lineH = (float)(style.TextSize + style.LineSpacing);
            float barTop = firstY + TopPadding - scrollOffset;
            float barBottom = lastLineY + lineH + TopPadding - scrollOffset;

            // Cull.
            if (barBottom < top - scrollOffset || barTop > bottom - scrollOffset)
            {
                continue;
            }

            float barX = ContentX(d - 1);
            canvas.FillColor = style.BlockquoteBar;
            canvas.FillRectangle(barX, barTop, (float)style.BlockquoteBarWidth, barBottom - barTop);
        }
    }

    private float ContentX(int depth) => depth * (float)(style.BlockquoteIndent + style.BlockquoteBarWidth + style.BlockquotePadding);

    private static float ContentHeight(IReadOnlyList<LayoutLine> lines) =>
        lines.Count == 0 ? 0 : lines[^1].Y + lines[^1].Height;

    private void PaintJumpToBottom(ICanvas canvas, float viewWidth, float viewHeight)
    {
        const float size = 32;
        float x = viewWidth - size - 8;
        float y = viewHeight - size - 8;

        canvas.FillColor = new Color(0, 0, 0, 128);
        canvas.FillRoundedRectangle(x, y, size, size, 8);

        float cx = x + size / 2;
        float cy = y + size / 2;
        var chevron = new PathF()
            .MoveTo(cx - 6, cy - 3)
            .LineTo(cx, cy + 3)
            .LineTo(cx + 6, cy - 3);
        canvas.StrokeColor = Colors.White;
        canvas.StrokeSize = 2;
        canvas.DrawPath(chevron);
    }
}
