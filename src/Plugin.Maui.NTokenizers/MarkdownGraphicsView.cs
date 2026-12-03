using System.Text;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Devices;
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

    // The space advance per (family kind, style, weight), derived once from the canvas
    // (Win2D strips trailing whitespace from measurements).
    private readonly Dictionary<(bool Monospace, FontStyleType Style, int Weight), float> spaceAdvances = new();

    private CancellationTokenSource? parseCts;
    private float viewWidth;
    private bool canvasReady;
    private SharedCoreSink sink;
    private readonly SharedCoreOpQueue queue;

    // Resolved font family strings (the canvas understands family sources, not raw
    // aliases). Lazily resolved through MAUI's font registrar once the handler is attached.
    private string proportionalFamily = string.Empty;
    private string monospaceFamily = DefaultMonospaceFamily;
    private bool proportionalFamilyResolved;
    private bool monospaceFamilyResolved;

    /// <summary>Raised on the main thread whenever the content height changes.</summary>
    public event Action? ContentHeightChanged;

    /// <summary>The total content height in DIPs.</summary>
    public double ContentHeight => sink.ContentHeight;

    public static readonly BindableProperty StreamProperty =
        BindableProperty.Create(
            nameof(Stream),
            typeof(Stream),
            typeof(MarkdownGraphicsView),
            null,
            BindingMode.TwoWay,
            propertyChanged: (obj, _, newValue) =>
                ((MarkdownGraphicsView)obj).OnStreamChanged((Stream?)newValue));

    /// <summary>
    /// The Markdown content as a <see cref="Stream"/>. Setting a new stream cancels
    /// the previous parse, clears the document, and starts a new parse on a background
    /// task. Use <see cref="Text"/> for binding to a <c>string</c> from a ViewModel.
    /// </summary>
    public Stream? Stream
    {
        get => (Stream?)GetValue(StreamProperty);
        set => SetValue(StreamProperty, value);
    }

    public static readonly BindableProperty TextProperty =
        BindableProperty.Create(
            nameof(Text),
            typeof(string),
            typeof(MarkdownGraphicsView),
            null,
            propertyChanged: (obj, _, newValue) =>
                ((MarkdownGraphicsView)obj).OnTextChanged((string?)newValue));

    /// <summary>
    /// The Markdown content as a <c>string</c>. Bindable — set it from a ViewModel
    /// to update the rendered document. Cancels any in-flight parse and starts a new
    /// one on the main thread. Setting this also updates the underlying <see cref="Stream"/>.
    /// </summary>
    public string? Text
    {
        get => (string?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public static readonly BindableProperty IsStreamingProperty =
        BindableProperty.Create(
            nameof(IsStreaming),
            typeof(bool),
            typeof(MarkdownGraphicsView),
            false,
            BindingMode.OneWayToSource);

    /// <summary>
    /// Whether a parse is currently in progress. Set by the control — bind it
    /// (<c>OneWayToSource</c>) to drive an activity indicator from a ViewModel.
    /// </summary>
    public bool IsStreaming
    {
        get => (bool)GetValue(IsStreamingProperty);
        set => SetValue(IsStreamingProperty, value);
    }

    public static readonly BindableProperty FontProperty =
        BindableProperty.Create(
            nameof(Font),
            typeof(string),
            typeof(MarkdownGraphicsView),
            string.Empty,
            propertyChanged: (obj, _, _) => ((MarkdownGraphicsView)obj).OnFontChanged());

    /// <summary>
    /// The body font family: the name of a font the app author registered through the
    /// MAUI font collection (a <c>FontManager</c> alias such as "Fira Code"), or a plain
    /// platform family name. Empty (the default) means the system default font. A name
    /// that is not registered does not throw — the platform resolves it with a silent
    /// fallback. Changing this while the document is streaming rebuilds the layout and
    /// scrolls the parent <c>ScrollView</c> to the top, so the switch is visible from the
    /// start of the document.
    /// </summary>
    public string Font
    {
        get => (string)GetValue(FontProperty);
        set => SetValue(FontProperty, value ?? string.Empty);
    }

    public static readonly BindableProperty MonospaceFontProperty =
        BindableProperty.Create(
            nameof(MonospaceFont),
            typeof(string),
            typeof(MarkdownGraphicsView),
            string.Empty,
            propertyChanged: (obj, _, _) => ((MarkdownGraphicsView)obj).OnFontChanged());

    /// <summary>
    /// The monospace font family used for inline code: the name of a font the app author
    /// registered through the MAUI font collection (such as "JetBrains Mono"), or a plain
    /// platform family name. Empty (the default) means the platform monospace default.
    /// A name that is not registered does not throw — the platform resolves it with a
    /// silent fallback. Changing it behaves like <see cref="Font"/>.
    /// </summary>
    public string MonospaceFont
    {
        get => (string)GetValue(MonospaceFontProperty);
        set => SetValue(MonospaceFontProperty, value ?? string.Empty);
    }

    /// <summary>Typographic style (POC: fixed light colors).</summary>
    public new MarkdownStyle Style
    {
        get => style;
        set
        {
            style = value;
            // The style's FontFamily participates in family resolution and its metrics
            // change the layout: both caches go with it.
            proportionalFamilyResolved = false;
            monospaceFamilyResolved = false;
            spaceAdvances.Clear();
            Rebuild();
            Invalidate();
        }
    }

    public MarkdownGraphicsView()
    {
        renderer = new MarkdownRenderer(style, ResolveFamily);
        sink = new SharedCoreSink(style, MeasureWidth);
        drawable = new MarkdownDrawable(this);
        Drawable = drawable;
        dispatcher = Dispatcher;
        queue = new SharedCoreOpQueue(dispatcher, DrainAndApply);

        // Start with a reasonable default height so the Win2D rendering surface is
        // created at a size that can hold content. The surface is only resized when
        // the platform handler observes a size change; setting HeightRequest before
        // the first paint ensures the surface is created at a useful size.
        HeightRequest = 400;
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

    private void OnTextChanged(string? newText)
    {
        if (newText is null)
        {
            Stream = null;
        }
        else
        {
            Stream = new MemoryStream(Encoding.UTF8.GetBytes(newText));
        }
    }

    /// <summary>
    /// A font changed: the resolved families and the measured space advances are stale
    /// and the layout is a new pass over the full write stream. The parent ScrollView
    /// jumps (not animates) to the top so the document re-reads from the start under the
    /// new font, and the in-flight parse simply continues into the rebuilt sink.
    /// </summary>
    private void OnFontChanged()
    {
        proportionalFamilyResolved = false;
        monospaceFamilyResolved = false;
        spaceAdvances.Clear();
        Rebuild();
        Invalidate();
        ScrollToTop();
    }

    /// <summary>Scrolls the first enclosing <c>ScrollView</c> to the top (instant).</summary>
    private void ScrollToTop()
    {
        Element? element = this;
        while (element is not null)
        {
            if (element is ScrollView scroll)
            {
                _ = scroll.ScrollToAsync(0, 0, false);
                return;
            }
            element = element.Parent;
        }
    }

    /// <summary>The platform monospace default (<c>MonospaceFont</c> empty).</summary>
    private static string DefaultMonospaceFamily
    {
        get
        {
            DevicePlatform platform = DeviceInfo.Platform;
            if (platform == DevicePlatform.Android)
            {
                return "monospace";
            }
            if (platform == DevicePlatform.WinUI)
            {
                return "Consolas";
            }
            if (platform == DevicePlatform.iOS || platform == DevicePlatform.MacCatalyst)
            {
                return "Menlo";
            }
            return "monospace";
        }
    }

    /// <summary>
    /// The family string a run is laid out with: the view's font property
    /// (the proportional body also falls back to the style's <c>FontFamily</c>), resolved
    /// through MAUI's font registrar, else the platform default. A missing font never
    /// throws — the platform resolves unknown family names with a silent fallback.
    /// </summary>
    private string ResolveFamily(bool monospace)
    {
        if (monospace)
        {
            if (!monospaceFamilyResolved)
            {
                string? resolved = ResolveFontName(MonospaceFont);
                if (resolved is null)
                {
                    return DefaultMonospaceFamily; // not resolvable yet: retry next time
                }
                monospaceFamily = resolved;
                monospaceFamilyResolved = true;
            }
            return monospaceFamily;
        }

        if (!proportionalFamilyResolved)
        {
            string? resolved = ResolveFontName(Font) ?? ResolveFontName(style.FontFamily);
            if (resolved is null)
            {
                return string.Empty; // system default; not resolvable yet: retry
            }
            proportionalFamily = resolved;
            proportionalFamilyResolved = true;
        }
        return proportionalFamily;
    }

    /// <summary>
    /// Resolves an app-registered font alias through MAUI's font registrar. Returns null
    /// when the name is empty or the handler is not attached yet. Unregistered names are
    /// passed through so the platform can apply its normal fallback.
    /// </summary>
    private string? ResolveFontName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var fontRegistrar = Handler?.MauiContext?.Services.GetService(typeof(IFontRegistrar)) as IFontRegistrar;
        if (fontRegistrar is null)
        {
            return null;
        }

        return fontRegistrar.GetFont(name) ?? name;
    }

    private void OnStreamChanged(Stream? newStream)
    {
        parseCts?.Cancel();
        parseCts?.Dispose();
        parseCts = null;
        queue.Clear();
        ops.Clear();
        Rebuild();
        if (newStream is not null)
        {
            StartParse(newStream);
        }
        else
        {
            SetValue(IsStreamingProperty, false);
        }
        Invalidate();
    }

    private void StartParse(Stream stream)
    {
        parseCts = new CancellationTokenSource();
        var token = parseCts.Token;
        SetValue(IsStreamingProperty, true);
        // The root context dispatches the root-level tokens; blockquote sub-documents
        // recurse into child contexts (the frame stack is per-parse, never shared).
        var root = new SharedCoreContext(queue, style, SharedCoreBlockKind.None);
        _ = Task.Run(() =>
        {
            var tokenizer = MarkdownTokenizer.Create();
            tokenizer.ParseAsync(stream, Encoding.UTF8, token, root.WriteTokenAsync);
            dispatcher.Dispatch(() =>
            {
                if (!token.IsCancellationRequested)
                {
                    SetValue(IsStreamingProperty, false);
                }
            });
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
                sink.Write(op.Text, op.FontStyle, op.Weight, op.Color, op.Monospace);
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
        // extent. The minimum is 400 (matching the initial HeightRequest) so the Win2D
        // rendering surface is never created at a near-zero size that would clip all
        // content.
        double newHeight = Math.Max(sink.ContentHeight + MarkdownRenderer.TopPadding, 400);
        if (Math.Abs(newHeight - HeightRequest) > 0.5)
        {
            HeightRequest = newHeight;
        }
        ContentHeightChanged?.Invoke();
    }

    // Measures a text run for the sink. Win2D (DWrite) strips trailing whitespace from
    // text measurements, so the real space advance is added back, derived from a
    // difference measurement that is immune to stripping.
    private float MeasureWidth(string text, FontStyleType fontStyle, int weight, bool monospace)
    {
        var canvas = drawable.Canvas;
        if (canvas is not null && text.Length > 0)
        {
            var font = new GFont(ResolveFamily(monospace), weight, fontStyle);
            float size = (float)style.TextSize;
            float width = canvas.GetStringSize(text, font, size).Width;

            int trailing = 0;
            for (int i = text.Length - 1; i >= 0 && text[i] == ' '; i--)
            {
                trailing++;
            }

            if (trailing > 0)
            {
                width += trailing * SpaceAdvance(monospace, fontStyle, weight, font, size);
            }

            return width;
        }

        // Fallback before the first paint: uniform per-character estimate. The first
        // canvas-backed rebuild (canvasReady in Draw) replaces every width.
        const float avgAdvance = 0.56f;
        return text.Length * avgAdvance * (float)style.TextSize;
    }

    private float SpaceAdvance(bool monospace, FontStyleType fontStyle, int weight, GFont font, float size)
    {
        var key = (monospace, fontStyle, weight);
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
