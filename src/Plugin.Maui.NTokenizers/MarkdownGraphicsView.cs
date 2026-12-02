using System.Text;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using NTokenizers.Markdown;
using Plugin.Maui.NTokenizers.Internal;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

using GFont = Microsoft.Maui.Graphics.Font;

/// <summary>
/// Streaming Markdown control for .NET MAUI. Renders Markdown tokens as they stream
/// in, as in an AI chat interface. The control grows vertically with its content
/// (<c>HeightRequest</c> tracks <see cref="ContentHeight"/>); scrolling is
/// delegated to a parent <c>ScrollView</c>. During streaming, the parent can watch
/// <see cref="ContentHeightChanged"/> to auto-scroll to the bottom (sticky bottom).
///
/// Layout runs on the shared core: the parse thread feeds the full <c>NTokenizers</c>
/// token stream (with metadata) through per-level block contexts, and the contexts write
/// a forward-only stream of write operations that the main thread replays into the
/// frame-stack geometry sink; the sink emits the line geometry the MarkdownRenderer
/// paints. A resize or the first canvas-backed measurement is a new layout pass over the
/// full write stream.
/// </summary>
public class MarkdownGraphicsView : GraphicsView
{
    private MarkdownStyle style = new();
    private readonly MarkdownRenderer renderer;
    private readonly IDispatcher dispatcher;
    private readonly MarkdownDrawable drawable;

    // The full write stream of the current parse (main thread): replayed on resize and
    // on the first canvas-backed remeasure.
    private readonly List<SharedCoreWriteOp> ops = new();

    // The space advance per (style, weight), derived once from the canvas
    // (Win2D strips trailing whitespace from measurements).
    private readonly Dictionary<(FontStyleType Style, int Weight), float> spaceAdvances = new();

    private CancellationTokenSource? parseCts;
    private Stream? stream;
    private float viewWidth;
    private bool canvasReady;
    private SharedCoreSink sink;
    private readonly SharedCoreOpQueue queue;

    /// <summary>Raised on the main thread whenever the content height changes.</summary>
    public event Action? ContentHeightChanged;

    /// <summary>The total content height in DIPs.</summary>
    public double ContentHeight => sink.ContentHeight;

    /// <summary>
    /// The Markdown content stream. Setting a new stream cancels the previous parse,
    /// clears the document, and starts a new parse on a background task.
    /// </summary>
    public Stream? Stream
    {
        get => stream;
        set
        {
            parseCts?.Cancel();
            parseCts?.Dispose();
            parseCts = null;
            queue.Clear();
            ops.Clear();
            stream = value;
            Rebuild();
            if (value is not null)
            {
                StartParse(value);
            }
            Invalidate();
        }
    }

    /// <summary>
    /// Convenience: UTF-8 <see cref="MemoryStream"/> wrapping the text.
    /// </summary>
    public string? Text
    {
        get => stream is MemoryStream ms ? Encoding.UTF8.GetString(ms.ToArray()) : null;
        set => Stream = value is null ? null : new MemoryStream(Encoding.UTF8.GetBytes(value));
    }

    /// <summary>Typographic style (POC: fixed light colors).</summary>
    public new MarkdownStyle Style
    {
        get => style;
        set
        {
            style = value;
            Rebuild();
            Invalidate();
        }
    }

    public MarkdownGraphicsView()
    {
        renderer = new MarkdownRenderer(style);
        sink = new SharedCoreSink(style, MeasureWidth);
        drawable = new MarkdownDrawable(this);
        Drawable = drawable;
        dispatcher = Dispatcher;
        queue = new SharedCoreOpQueue(dispatcher, DrainAndApply);

        Background = new SolidColorBrush(Colors.White);

        SizeChanged += (s, e) =>
        {
            float oldWidth = viewWidth;
            viewWidth = (float)Width;
            if (Math.Abs(viewWidth - oldWidth) > 0.001f)
            {
                // A resize is a new layout pass: replay the full write stream.
                Rebuild();
            }
            Invalidate();
        };
    }

    private void StartParse(Stream stream)
    {
        parseCts = new CancellationTokenSource();
        var token = parseCts.Token;
        // The root context dispatches the root-level tokens; blockquote sub-documents
        // recurse into child contexts (the frame stack is per-parse, never shared).
        var root = new SharedCoreContext(queue, style, SharedCoreBlockKind.None);
        _ = Task.Run(() =>
        {
            var tokenizer = MarkdownTokenizer.Create();
            tokenizer.ParseAsync(stream, Encoding.UTF8, token, root.WriteTokenAsync);
        }, token);
    }

    private void DrainAndApply()
    {
        var batch = queue.Drain();
        if (batch.Count == 0)
        {
            return;
        }

        // Forward-only: the new ops continue the sink exactly where the last batch left
        // it — the console's property, kept for the geometry backend.
        ops.AddRange(batch);
        foreach (var op in batch)
        {
            Apply(op);
        }
        UpdateHeight();
        Invalidate();
    }

    private void Apply(SharedCoreWriteOp op)
    {
        switch (op.Op)
        {
            case SharedCoreOp.PushQuote:
                sink.PushQuoteFrame();
                break;
            case SharedCoreOp.PopQuote:
                sink.PopQuoteFrame();
                break;
            case SharedCoreOp.Write:
                sink.Write(op.Text, op.FontStyle, op.Weight, op.Color);
                break;
            case SharedCoreOp.BlankLine:
                sink.BlankLine();
                break;
            case SharedCoreOp.EnsureNewLine:
                sink.EnsureNewLine();
                break;
            case SharedCoreOp.FinishLine:
                sink.FinishLine();
                break;
        }
    }

    /// <summary>Replays the full write stream into a clean sink (reset, resize, remeasure).</summary>
    private void Rebuild()
    {
        sink.Reset();
        sink.SetWidth(viewWidth);
        foreach (var op in ops)
        {
            Apply(op);
        }
        UpdateHeight();
    }

    private void UpdateHeight()
    {
        // Grow the view to fit its content so the parent ScrollView can scroll it.
        // Add the renderer's top padding so the scrollable range covers the full drawn
        // extent.
        HeightRequest = Math.Max(sink.ContentHeight + MarkdownRenderer.TopPadding, 1);
        ContentHeightChanged?.Invoke();
    }

    // Measures a text run for the sink. Win2D (DWrite) strips trailing whitespace from
    // text measurements, so the real space advance is added back, derived from a
    // difference measurement that is immune to stripping.
    private float MeasureWidth(string text, FontStyleType fontStyle, int weight)
    {
        var canvas = drawable.Canvas;
        if (canvas is not null && text.Length > 0)
        {
            var font = new GFont(style.FontFamily, weight, fontStyle);
            float size = (float)style.TextSize;
            float width = canvas.GetStringSize(text, font, size).Width;

            int trailing = 0;
            for (int i = text.Length - 1; i >= 0 && text[i] == ' '; i--)
            {
                trailing++;
            }

            if (trailing > 0)
            {
                width += trailing * SpaceAdvance(fontStyle, weight, font, size);
            }

            return width;
        }

        // Fallback before the first paint: uniform per-character estimate. The first
        // canvas-backed rebuild (canvasReady in Draw) replaces every width.
        const float avgAdvance = 0.56f;
        return text.Length * avgAdvance * (float)style.TextSize;
    }

    private float SpaceAdvance(FontStyleType fontStyle, int weight, GFont font, float size)
    {
        var key = (fontStyle, weight);
        if (!spaceAdvances.TryGetValue(key, out float advance))
        {
            var canvas = drawable.Canvas;
            advance = canvas is not null
                ? canvas.GetStringSize("a a", font, size).Width - canvas.GetStringSize("aa", font, size).Width
                : 0.25f * size;
            spaceAdvances[key] = advance;
        }
        return advance;
    }

    private sealed class MarkdownDrawable : IDrawable
    {
        private readonly MarkdownGraphicsView view;

        public MarkdownDrawable(MarkdownGraphicsView view)
        {
            this.view = view;
        }

        public ICanvas? Canvas { get; private set; }

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            Canvas = canvas;
            if (!view.canvasReady)
            {
                // The first layout pass used the per-character fallback: rebuild with the
                // real canvas measurements.
                view.canvasReady = true;
                view.spaceAdvances.Clear();
                view.Rebuild();
                view.UpdateHeight();
            }
            // Always render from the top — the parent ScrollView handles the offset.
            view.renderer.Paint(canvas, view.sink.Lines, view.viewWidth, (float)view.Height, 0);
        }
    }
}
