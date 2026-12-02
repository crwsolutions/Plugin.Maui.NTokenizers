using Microsoft.Maui.Graphics;
using Plugin.Maui.NTokenizers.Internal;

namespace Plugin.Maui.NTokenizers.ShowCase.Experiment.SharedCore;

// The POC layout model (internal) — aliased: Microsoft.Maui.Graphics has its own
// LayoutLine/TextSegment types.
using LayoutLine = Plugin.Maui.NTokenizers.Internal.LayoutLine;
using TextSegment = Plugin.Maui.NTokenizers.Internal.TextSegment;

/// <summary>
/// DE-RISKING EXPERIMENT (blockquote is the first block) — the geometry sink of the
/// shared-core hypothesis. A faithful port of the console renderer's <c>MarkdownStream</c>
/// (NTokenizers.Extensions.Spectre.Console, Writers/MarkdownStream.cs): a forward-only
/// line writer with a stack of left-side frames. The console backend (the ANSI cursor) is
/// replaced by geometry: it emits <see cref="LayoutLine"/> objects — the same model the
/// POC's LayoutEngine produces and the POC's MarkdownRenderer paints — so the existing
/// renderer is reused unchanged.
///
/// The frame stack is the shared left side: every line a block writes is born with the
/// composed prefix of all active frames, so nested decoration (the blockquote bar) is
/// free — a child context never messages the parent.
///
/// Not production code: quote frames only (item/marker frames come with the list block);
/// word-level wrap (a word wider than the full line overflows unsplit — the POC's
/// per-character SplitWord is not ported here).
/// </summary>
internal sealed class SharedCoreSink
{
    /// <summary>Measures a text run's width in the given style (canvas-backed once available).</summary>
    public delegate float MeasureWidthFunc(string text, FontStyleType style, int weight);

    private sealed class Frame
    {
        public float Width;      // Prefix width this frame contributes (fixed while active).
        public int QuoteLevels;  // Blockquote bars the renderer paints for lines under this frame.
        public bool FirstLineDone;
    }

    private readonly MarkdownStyle _style;
    private readonly MeasureWidthFunc _measure;
    private readonly List<Frame> _frames = new();
    private readonly List<LayoutLine> _lines = new();

    private float _width;
    private float _cursorX; // Content X on the current line (relative to the line's ContentX).
    private float _cursorY;
    private bool _lineStarted;
    private bool _lineHasContent;

    public IReadOnlyList<LayoutLine> Lines => _lines;

    public float ContentHeight => _lines.Count == 0 ? 0 : _lines[^1].Y + _lines[^1].Height;

    private float LineHeight => (float)(_style.TextSize + _style.LineSpacing);

    internal SharedCoreSink(MarkdownStyle style, MeasureWidthFunc measure)
    {
        _style = style;
        _measure = measure;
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
    }

    // -- The left side (frame stack) ---------------------------------------------------

    /// <summary>
    /// Pushes a blockquote frame: it contributes the per-level bar region
    /// (indent + bar + padding) to every line written while it is active, and tells the
    /// renderer to paint one blockquote bar for those lines.
    /// </summary>
    public void PushQuoteFrame()
    {
        _frames.Add(new Frame
        {
            Width = (float)(_style.BlockquoteIndent + _style.BlockquoteBarWidth + _style.BlockquotePadding),
            QuoteLevels = 1,
        });
    }

    public void PopQuoteFrame()
    {
        if (_frames.Count > 0)
        {
            _frames.RemoveAt(_frames.Count - 1);
        }
    }

    private int Depth
    {
        get
        {
            int depth = 0;
            foreach (var f in _frames)
            {
                depth += f.QuoteLevels;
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
                w += f.Width;
            }
            return w;
        }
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
        _lines.Add(new LayoutLine
        {
            Y = _cursorY,
            Height = LineHeight,
            BlockquoteDepth = Depth,
            ContentX = PrefixWidth,
        });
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

        _lineStarted = false;
        _lineHasContent = false;
        _cursorX = 0;
        _cursorY += LineHeight;

        // Every active frame moves to its continuation (gutter) form
        // (console: EndLine). Quote frames have no text; item frames will.
        foreach (var f in _frames)
        {
            f.FirstLineDone = true;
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

    // -- Content --------------------------------------------------------------------------

    /// <summary>
    /// Writes text: the text is split on '\n'; each terminated part is a line, laid out
    /// word by word (greedy, the POC LayoutEngine's policy). A word that no longer fits
    /// starts a fresh line (rebuilding the left side); a line never starts with a space;
    /// a word wider than the whole line overflows unsplit.
    ///
    /// The console instead writes the part as is and relies on the terminal to reflow an
    /// overflowing line — a canvas does not reflow, so the geometry backend must wrap on
    /// its own (the first real difference the experiment has found between the backends).
    /// </summary>
    public void Write(string text, FontStyleType fontStyle, int weight, Color color)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var parts = text.Split('\n');
        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i].Replace("\r", "");
            bool terminated = i < parts.Length - 1;

            if (part.Length > 0)
            {
                WritePart(part, fontStyle, weight, color);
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

    /// <summary>Lays out one '\n'-free part into the line(s), word by word.</summary>
    private void WritePart(string part, FontStyleType fontStyle, int weight, Color color)
    {
        StartLine();

        int start = 0;
        int len = part.Length;
        while (start < len)
        {
            // A line never starts with a space: a token may start with the space that
            // separates it from the previous token (e.g. ' text.' after 'example').
            // On the console that space is invisible at the line start; on screen it
            // would shift the word, so it is dropped while the line is still empty.
            if (!_lineHasContent)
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
            int wordStart = start;
            while (start < len && part[start] != ' ')
            {
                start++;
            }
            if (start < len)
            {
                start++; // the trailing space travels with the word
            }

            string word = part[wordStart..start];
            float w = _measure(word, fontStyle, weight);

            // Wrap: if this word would overflow and the line already carries content,
            // start a fresh line (rebuilding the left side) first. A word wider than
            // the whole line overflows unsplit.
            if (_lineHasContent && _cursorX + w > _width - PrefixWidth)
            {
                EndLine();
                StartLine();
            }

            _lines[^1].Segments.Add(new TextSegment
            {
                Text = word,
                X = _cursorX,
                Width = w,
                FontStyle = fontStyle,
                Weight = weight,
                Color = color,
            });
            _cursorX += w;
            _lineHasContent = true;
        }
    }
}
