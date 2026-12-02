using System.Text;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using NTokenizers.Markdown;
using Plugin.Maui.NTokenizers.Internal;

namespace Plugin.Maui.NTokenizers.ShowCase.Experiment.SharedCore;

using GFont = Microsoft.Maui.Graphics.Font;

/// <summary>
/// DE-RISKING EXPERIMENT (blockquote is the first block): the MAUI backend of the shared
/// core. It consumes the full <c>NTokenizers</c> token stream with metadata (a faithful
/// port of the console renderer's MarkdownWriter/MarkdownBlockContext pair), and the
/// block contexts write a forward-only stream of <see cref="SharedCoreWriteOp"/>s through
/// <see cref="SharedCoreOpQueue"/>. The main thread replays the ops into the
/// <see cref="SharedCoreSink"/> (frame-stack geometry) and paints the resulting
/// <see cref="LayoutLine"/>s with the POC's unchanged <see cref="MarkdownRenderer"/> —
/// proving "one core, two backends": console (ANSI cursor) and MAUI (measured geometry).
///
/// The write stream is kept in full: a resize or a remeasure is a new layout pass that
/// replays the whole stream into a clean sink at the new width (the console keeps the
/// window width cached in the stream instead).
///
/// Not production code: paragraphs and blockquotes only; the layout wraps word by word
/// (a single word wider than the line overflows unsplit — the POC's per-character
/// SplitWord is not ported).
/// </summary>
public class SharedCoreMarkdownView : GraphicsView
{
    private readonly MarkdownStyle style = new();
    private readonly MarkdownRenderer renderer;
    private readonly IDispatcher dispatcher;
    private readonly SharedCoreDrawable drawable;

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

    public SharedCoreMarkdownView()
    {
        renderer = new MarkdownRenderer(style);
        sink = new SharedCoreSink(style, MeasureWidth);
        drawable = new SharedCoreDrawable(this);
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
        WriteLinesProbe(); // TEMPORARY diagnostic (mirrors the POC probe), remove later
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

    /// <summary>Replays the full write stream into a clean sink (resize / remeasure).</summary>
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
        // Grow the view to fit its content so the parent ScrollView can scroll it
        // (POC MarkdownGraphicsView pattern, including the renderer's top padding).
        HeightRequest = Math.Max(sink.ContentHeight + Internal.MarkdownRenderer.TopPadding, 1);
        ContentHeightChanged?.Invoke();
    }

    /// <summary>TEMPORARY: overwrites a temp file with the current layout lines. Remove.</summary>
    private void WriteLinesProbe()
    {
        try
        {
            var sb = new StringBuilder();
            foreach (var line in sink.Lines)
            {
                string first = line.Segments.Count > 0 ? line.Segments[0].Text : "<empty>";
                if (first.Length > 40)
                {
                    first = first[..40] + "…";
                }
                sb.AppendLine($"Y={line.Y:F1} H={line.Height:F1} d={line.BlockquoteDepth} x={line.ContentX:F1} '{first.Replace("\n", "\\n")}'");
            }
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "ntokenizers_sharedcore_lines_probe.txt"), sb.ToString());
        }
        catch
        {
            // ignore
        }
    }

    // Measures a text run for the sink. Win2D (DWrite) strips trailing whitespace from
    // text measurements, so the real space advance is added back, derived from a
    // difference measurement that is immune to stripping (POC LayoutEngine pattern).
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

    private sealed class SharedCoreDrawable : IDrawable
    {
        private readonly SharedCoreMarkdownView view;

        public SharedCoreDrawable(SharedCoreMarkdownView view)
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
                // real canvas measurements (POC MarkdownGraphicsView pattern).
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
