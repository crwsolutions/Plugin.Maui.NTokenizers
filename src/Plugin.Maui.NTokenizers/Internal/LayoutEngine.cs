using Microsoft.Maui.Graphics;
using NTokenizers.Markdown;

namespace Plugin.Maui.NTokenizers.Internal;

/// <summary>
/// Layout engine: converts the token stream into laid-out lines with greedy word-based
/// wrapping. The engine uses a <see cref="MeasureStringFunc"/> callback to measure text
/// widths, which the renderer provides via the <see cref="ICanvas"/> instance.
///
/// Word widths are cached at token-add time. When <see cref="Remeasure"/> is called
/// (e.g. when the draw canvas becomes available), all cached widths are re-measured
/// and the layout is rebuilt with the corrected values.
/// </summary>
internal sealed class LayoutEngine
{
    /// <summary>Measures the size of a text string with the given style.</summary>
    public delegate SizeF MeasureStringFunc(string text, double size, FontStyleType styleType, int weight);

    private readonly MarkdownStyle style;
    private readonly List<Word> words = new();
    private readonly List<LayoutLine> lines = new();
    private readonly MeasureStringFunc measureString;

    private float layoutWidth = -1;
    private bool remeasurePending;
    private int lastDepth = -1;

    private sealed record Word(string Text, int Depth, FontStyleType StyleType, int Weight, Color Color, bool TrailingNewLine, float Width);

    public LayoutEngine(MarkdownStyle style, MeasureStringFunc measureString)
    {
        this.style = style;
        this.measureString = measureString;
    }

    public IReadOnlyList<LayoutLine> Lines => lines;

    public float ContentHeight => lines.Count == 0 ? 0 : lines[^1].Y + lines[^1].Height;

    public void Clear()
    {
        words.Clear();
        lines.Clear();
        layoutWidth = -1;
        remeasurePending = false;
        lastDepth = -1;
    }

    /// <summary>Rebuilds all lines with the new width (used on resize).</summary>
    public void Relayout(float width)
    {
        layoutWidth = width;
        Rebuild(width);
    }

    /// <summary>
    /// Re-measures all cached word widths and rebuilds the layout. Called when the
    /// draw canvas becomes available (the first layout pass may have used the rough
    /// fallback estimator because the canvas was not yet ready).
    /// </summary>
    public void Remeasure()
    {
        if (words.Count == 0)
        {
            return;
        }

        for (int i = 0; i < words.Count; i++)
        {
            var w = words[i];
            if (w.Text.Length == 0)
            {
                continue;
            }
            float newWidth = (float)MeasureWidth(w.Text, w.StyleType, w.Weight);
            words[i] = w with { Width = newWidth };
        }

        if (layoutWidth > 0)
        {
            Rebuild(layoutWidth);
        }
    }

    private float LineHeight => (float)(style.TextSize + style.LineSpacing);

    private float ContentX(int depth) => depth * (float)(style.BlockquoteIndent + style.BlockquoteBarWidth + style.BlockquotePadding);

    private float ContentWidth(float width, int depth) => MathF.Max(1, width - ContentX(depth));

    /// <summary>Processes one batch of tokens in parse order (main thread).</summary>
    public void ApplyTokens(IReadOnlyList<(MarkdownToken Token, int QuoteDepth)> batch, float width, bool canvasReady)
    {
        foreach (var (token, depth) in batch)
        {
            // The tokenizer drops the trailing \n tokens where a blockquote
            // actually ends, so without this the text after the quote would
            // run into the last quoted line. A blockquote end always starts a
            // new line: when the depth drops and the previous word is not
            // already a line break, add one. Idempotent — where the \n tokens
            // are still present nothing is added, so existing spacing is
            // never doubled.
            if (depth < lastDepth && !LastWordIsLineBreak())
            {
                var (_, _, color) = style.GetStyle(MarkdownTokenType.Text);
                words.Add(new Word("", depth, FontStyleType.Normal, 0, color, true, 0));
            }
            lastDepth = depth;

            // ParagraphBlockStart/End carry no layout of their own: line breaks
            // are driven by the \n tokens the tokenizer preserves (it is shared
            // with console use and stays faithful to the source). A blank line
            // in the source renders as an empty line here.
            switch (token.TokenType)
            {
                case MarkdownTokenType.Text:
                case MarkdownTokenType.Italic:
                case MarkdownTokenType.Bold:
                case MarkdownTokenType.BoldItalic:
                    HandleTextToken(token, depth, canvasReady);
                    break;
            }
        }

        layoutWidth = width;
        remeasurePending = !canvasReady && words.Count > 0;
        Rebuild(width);
    }

    private bool LastWordIsLineBreak()
        => words.Count > 0 && words[^1].Text.Length == 0 && words[^1].TrailingNewLine;

    private void HandleTextToken(MarkdownToken token, int depth, bool canvasReady)
    {
        var (fontStyleType, weight, color) = style.GetStyle(token.TokenType);
        string value = token.Value;

        int i = 0;
        int len = value.Length;
        // A token may start with the space that separates it from the
        // previous token (the tokenizer attaches that space to the
        // following token, e.g. Text ' text.' after Italic 'example').
        // A space is a character like any other: it is kept in the first
        // word and rendered as is. Rebuild drops it when the word lands at
        // the start of a line, where a space has nothing to separate.
        bool firstWord = true;
        while (i < len)
        {
            // Standalone newline token (just \n): force a line break.
            if (value[i] == '\n')
            {
                i++;
                words.Add(new Word("", depth, FontStyleType.Normal, 0, color, true, 0));
                continue;
            }
            int start = i;
            if (firstWord && value[start] == ' ')
            {
                i = start + 1;
            }
            // Collapse any further consecutive whitespace (extra spaces, tabs).
            while (i < len && char.IsWhiteSpace(value[i]) && value[i] != '\n')
            {
                i++;
            }
            if (i >= len)
            {
                break;
            }
            while (i < len && !char.IsWhiteSpace(value[i]))
            {
                i++;
            }
            if (i == start)
            {
                break;
            }
            string word = value[start..i];
            // Include the trailing space in the word so its width is measured
            // together with the text (a standalone space measures as 0 in Win2D).
            if (i < len && value[i] == ' ')
            {
                word += ' ';
                i++;
            }
            bool trailingNewLine = false;
            if (word.Length > 0 && word[^1] == '\n')
            {
                word = word[..^1];
                trailingNewLine = true;
            }
            if (word.Length == 0)
            {
                continue;
            }
            float w = (float)MeasureWidth(word, fontStyleType, weight);
            words.Add(new Word(word, depth, fontStyleType, weight, color, trailingNewLine, w));
            firstWord = false;
        }
    }

    private void Rebuild(float width)
    {
        lines.Clear();
        float cursorX = 0;
        float cursorY = 0;
        int currentDepth = -1;

        int i = 0;
        while (i < words.Count)
        {
            var word = words[i];

            // Standalone newline token (empty text, TrailingNewLine=true):
            // the authoritative line break — move to the next line.
            if (word.Text.Length == 0 && word.TrailingNewLine)
            {
                cursorY += LineHeight;
                cursorX = ContentX(word.Depth);
                i++;
                continue;
            }

            float wordWidth = word.Width;
            int depth = word.Depth;
            float x = ContentX(depth);
            float available = ContentWidth(width, depth);

            // New depth (blockquote boundary): reset the x cursor to this
            // depth's indent. Vertical separation already came from the \n
            // tokens preceding the boundary, or from the synthetic break
            // ApplyTokens adds where the tokenizer dropped them.
            if (depth != currentDepth)
            {
                currentDepth = depth;
                cursorX = x;
            }

            // A word may start with the space that separates it from the
            // previous token. At the start of a line that space has nothing
            // to separate, so drop it: a line never begins with a space.
            if (word.Text.Length > 0 && word.Text[0] == ' ' && cursorX <= x + 0.01f)
            {
                int s = 1;
                while (s < word.Text.Length && word.Text[s] == ' ')
                {
                    s++;
                }
                string stripped = word.Text[s..];
                if (stripped.Length == 0)
                {
                    i++;
                    continue;
                }
                word = word with { Text = stripped };
                wordWidth = (float)MeasureWidth(stripped, word.StyleType, word.Weight);
            }

            if (cursorX + wordWidth > x + available)
            {
                if (cursorX > x)
                {
                    cursorY += LineHeight;
                    cursorX = x;
                }
                else
                {
                    // Word wider than the full line: split per character.
                    SplitWord(word, x, available, ref cursorY, ref cursorX);
                    i++;
                    continue;
                }
            }

            EnsureLine(depth, x, ref cursorY);
            lines[^1].Segments.Add(new TextSegment
            {
                Text = word.Text,
                X = cursorX - x,
                Width = wordWidth,
                FontStyle = word.StyleType,
                Weight = word.Weight,
                Color = word.Color,
            });
            cursorX += wordWidth;

            if (word.TrailingNewLine)
            {
                cursorY += LineHeight;
            }
            i++;
        }
    }

    private void EnsureLine(int depth, float x, ref float cursorY)
    {
        if (lines.Count == 0 || lines[^1].Y != cursorY)
        {
            lines.Add(new LayoutLine
            {
                Y = cursorY,
                Height = LineHeight,
                BlockquoteDepth = depth,
                ContentX = x,
            });
        }
    }

    private void SplitWord(Word word, float x, float available, ref float cursorY, ref float cursorX)
    {
        string text = word.Text;
        int i = 0;
        while (i < text.Length)
        {
            int j = i;
            while (j < text.Length && cursorX + (float)MeasureWidth(text[i..j], word.StyleType, word.Weight) <= x + available)
            {
                j++;
            }
            if (j == i)
            {
                j = i + 1;
            }
            string segment = text[i..j];
            float segWidth = (float)MeasureWidth(segment, word.StyleType, word.Weight);

            EnsureLine(word.Depth, x, ref cursorY);
            lines[^1].Segments.Add(new TextSegment
            {
                Text = segment,
                X = cursorX - x,
                Width = segWidth,
                FontStyle = word.StyleType,
                Weight = word.Weight,
                Color = word.Color,
            });
            cursorX = x;
            i = j;
            if (i < text.Length)
            {
                cursorY += LineHeight;
            }
        }
    }

    private float MeasureWidth(string text, FontStyleType styleType, int weight)
    {
        return measureString(text, style.TextSize, styleType, weight).Width;
    }
}
