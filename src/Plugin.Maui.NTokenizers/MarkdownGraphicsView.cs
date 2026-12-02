using System.Text;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using NTokenizers.Markdown;
using Plugin.Maui.NTokenizers.Internal;

namespace Plugin.Maui.NTokenizers;

using GFont = Microsoft.Maui.Graphics.Font;

/// <summary>
/// Streaming Markdown control for .NET MAUI. Renders Markdown tokens as they stream
/// in, as in an AI chat interface. The control grows vertically with its content
/// (<see cref="HeightRequest"/> tracks <see cref="ContentHeight"/>); scrolling is
/// delegated to a parent <c>ScrollView</c>. During streaming, the parent can watch
/// <see cref="ContentHeightChanged"/> to auto-scroll to the bottom (sticky bottom).
/// </summary>
public class MarkdownGraphicsView : GraphicsView
{
    private readonly MarkdownDocumentModel model = new();
    private readonly IDispatcher dispatcher;
    private readonly MarkdownDrawable drawable;

    private CancellationTokenSource? parseCts;
    private float viewWidth;
    private bool canvasReady;

    private readonly LayoutEngine layout;
    private readonly MarkdownRenderer renderer;
    private MarkdownStyle style = new();

    private Stream? stream;

    /// <summary>Raised on the main thread whenever the content height changes.</summary>
    public event Action? ContentHeightChanged;

    /// <summary>The total content height in DIPs.</summary>
    public double ContentHeight => layout.ContentHeight;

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
            model.Clear();
            layout.Clear();
            stream = value;
            UpdateHeight();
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
            layout.Relayout(viewWidth);
            UpdateHeight();
            Invalidate();
        }
    }

    public MarkdownGraphicsView()
    {
        layout = new LayoutEngine(style, MeasureString);
        renderer = new MarkdownRenderer(style);
        drawable = new MarkdownDrawable(this);
        Drawable = drawable;
        dispatcher = Dispatcher;

        Background = new SolidColorBrush(Colors.White);

        SizeChanged += (s, e) =>
        {
            float oldWidth = viewWidth;
            viewWidth = (float)Width;
            if (Math.Abs(viewWidth - oldWidth) > 0.001f)
            {
                layout.Relayout(viewWidth);
                UpdateHeight();
            }
            Invalidate();
        };
    }

    private void StartParse(Stream stream)
    {
        parseCts = new CancellationTokenSource();
        var token = parseCts.Token;
        var pipeline = new TokenPipeline(model, dispatcher, DrainAndApply);
        pipeline.RunAsync(stream, token);
    }

    private void DrainAndApply()
    {
        var batch = model.Drain();
        if (batch.Count > 0)
        {
            layout.ApplyTokens(batch, viewWidth, canvasReady);
            WriteTokenProbe(batch); // TEMPORARY diagnostic, remove later
        }
        WriteLinesProbe(); // TEMPORARY diagnostic, remove later
        UpdateHeight();
        Invalidate();
    }

    private static readonly object ProbeGate = new();

    /// <summary>TEMPORARY: appends drained tokens (type, depth, value) to a temp file. Remove.</summary>
    private void WriteTokenProbe(List<(MarkdownToken Token, int QuoteDepth)> batch)
    {
        try
        {
            var sb = new System.Text.StringBuilder();
            foreach (var (token, depth) in batch)
            {
                string value = token.Value ?? "";
                value = value.Replace("\n", "\\n");
                if (value.Length > 40)
                {
                    value = value[..40] + "…";
                }
                sb.AppendLine($"d{depth} {token.TokenType} '{value}'");
            }
            lock (ProbeGate)
            {
                System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ntokenizers_tokens_probe.txt"), sb.ToString());
            }
        }
        catch
        {
            // ignore
        }
    }

    /// <summary>TEMPORARY: overwrites a temp file with the current layout lines. Remove.</summary>
    private void WriteLinesProbe()
    {
        try
        {
            var sb = new System.Text.StringBuilder();
            foreach (var line in layout.Lines)
            {
                string first = line.Segments.Count > 0 ? line.Segments[0].Text : "<empty>";
                if (first.Length > 40)
                {
                    first = first[..40] + "…";
                }
                sb.AppendLine($"Y={line.Y:F1} H={line.Height:F1} d={line.BlockquoteDepth} x={line.ContentX:F1} '{first.Replace("\n", "\\n")}'");
            }
            lock (ProbeGate)
            {
                System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ntokenizers_lines_probe.txt"), sb.ToString());
            }
        }
        catch
        {
            // ignore
        }
    }

    private void UpdateHeight()
    {
        // Grow the view to fit its content so the parent ScrollView can scroll it.
        // Add the renderer's top padding so the scrollable range covers the
        // full drawn extent.
        HeightRequest = Math.Max(layout.ContentHeight + Internal.MarkdownRenderer.TopPadding, 1);
        ContentHeightChanged?.Invoke();
    }

    private SizeF MeasureString(string text, double size, FontStyleType styleType, int weight)
    {
        var canvas = drawable.Canvas;
        if (canvas is not null && text.Length > 0)
        {
            var font = new GFont(style.FontFamily, weight, styleType);
            float width = canvas.GetStringSize(text, font, (float)size).Width;
            if (text[^1] == ' ')
            {
                // The layout embeds the word's trailing space in the measured
                // string, but Win2D (DWrite) strips trailing whitespace from
                // text measurements, so that space would measure as 0 and all
                // words would touch. Add the real space advance back, derived
                // from a difference measurement that is immune to stripping.
                float space = canvas.GetStringSize("a a", font, (float)size).Width
                            - canvas.GetStringSize("aa", font, (float)size).Width;
                width += space;
            }
            return new SizeF(width, (float)size);
        }
        // Fallback before the first paint: uniform per-character estimate.
        // Remeasure() replaces every cached width with the real canvas
        // measurement once the draw canvas is available.
        const float avgAdvance = 0.56f;
        return new SizeF(text.Length * avgAdvance * (float)size, (float)size);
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
                view.canvasReady = true;
                view.layout.Remeasure();
                view.UpdateHeight();
            }
            // Always render from the top — the parent ScrollView handles the offset.
            view.renderer.Paint(canvas, view.layout.Lines, view.viewWidth, (float)view.Height, 0);
        }
    }
}
