using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers.Internal;

using GFont = Microsoft.Maui.Graphics.Font;

/// <summary>
/// The shared <see cref="GraphicsView"/> plumbing of the rendering views: the write-op
/// list, the op queue, the geometry sink, the renderer, the drawable, the canvas-ready
/// rebuild, the measure/space-advance machinery, the font resolution, the height
/// tracking and <see cref="ContentHeight"/>. Extracted from <c>MarkdownView</c> verbatim
/// so the code views (Views/Code) share one host: they differ only in the parse that
/// feeds the op stream, which the derived views own.
///
/// <para>
/// The class is public only because C# does not let a public derived class (the code
/// views are public API) extend an internal base; the <c>Internal</c> namespace marks
/// it as implementation infrastructure — it is not a supported extension point.
/// </para>
/// </summary>
public abstract class CoreViewBase : GraphicsView
{
    private MarkdownStyle _style = new();
    private readonly MarkdownRenderer _renderer;
    private readonly IDispatcher _dispatcher;
    private readonly CoreViewDrawable _drawable;

    // The full write stream of the current parse (main thread): replayed on resize and
    // on the first canvas-backed remeasure.
    private readonly List<SharedCoreWriteOp> _ops = [];

    // The space advance per (family kind, style, weight), derived once from the canvas
    // (Win2D strips trailing whitespace from measurements).
    private readonly Dictionary<(bool Monospace, FontStyleType Style, int Weight), float> _spaceAdvances = [];

    // Assembly-scoped (private protected): the plumbing types are internal, and the
    // derived hosts (MarkdownView, CodeViewBase) live in this assembly.
    private protected CancellationTokenSource? _parseCts;
    private float _viewWidth;
    private bool _canvasReady;
    private protected readonly SharedCoreSink _sink;
    private protected readonly SharedCoreOpQueue _queue;

    // Resolved font family strings. Lazily resolved through MAUI's font registrar
    // once the handler is attached; on Windows the resource URI is bridged to the
    // font's true DirectWrite family name (WindowsFontLoader).
    private string _proportionalFamily = string.Empty;
    private string _monospaceFamily = DefaultMonospaceFamily;
    private bool _proportionalFamilyResolved;
    private bool _monospaceFamilyResolved;

    /// <summary>The total content height in DIPs.</summary>
    public double ContentHeight => _sink.ContentHeight;

    /// <summary>Raised on the main thread whenever the content height changed.</summary>
    public event Action? ContentHeightChanged;

    /// <summary>
    /// Typographic style (POC: fixed light colors). The style's FontFamily participates
    /// in family resolution and its metrics change the layout.
    /// </summary>
    public new MarkdownStyle Style
    {
        get => _style;
        set
        {
            _style = value;
            // The style's FontFamily participates in family resolution and its metrics
            // change the layout: both caches go with it.
            InvalidateFontCaches();
            Rebuild();
            Invalidate();
        }
    }

    protected CoreViewBase()
    {
        _renderer = new MarkdownRenderer(_style, ResolveFamily, UsesAndroidSystemMonospace);
        _sink = new SharedCoreSink(_style, MeasureWidth);
        _drawable = new CoreViewDrawable(this);
        Drawable = _drawable;
        _dispatcher = Dispatcher;
        _queue = new SharedCoreOpQueue(_dispatcher, DrainAndApply);

        // Start with a reasonable default height so the Win2D rendering surface is
        // created at a size that can hold content. The surface is only resized when
        // the platform handler observes a size change; setting HeightRequest before
        // the first paint ensures the surface is created at a useful size.
        HeightRequest = 400;
        Background = new SolidColorBrush(Colors.White);

        SizeChanged += (s, e) =>
        {
            var oldWidth = _viewWidth;
            _viewWidth = (float)Width;
            if (Math.Abs(_viewWidth - oldWidth) > 0.001f)
            {
                // A resize is a new layout pass: replay the full write stream.
                Rebuild();
            }
            Invalidate();
        };
    }

    /// <summary>
    /// The proportional (body) font family name the runs resolve through
    /// <see cref="ResolveFontName"/>; empty means the system default.
    /// </summary>
    protected virtual string ProportionalFontName => string.Empty;

    /// <summary>
    /// The monospace font family name the runs resolve through
    /// <see cref="ResolveFontName"/>; empty or unresolvable falls back to the platform
    /// monospace default.
    /// </summary>
    protected virtual string MonospaceFontName => string.Empty;

    private bool UsesAndroidSystemMonospace() =>
        OperatingSystem.IsAndroid() && string.IsNullOrWhiteSpace(MonospaceFontName);

    /// <summary>Raised by <see cref="UpdateHeight"/> whenever the content height changed.</summary>
    protected virtual void OnContentHeightChanged()
    {
    }

    /// <summary>Drops the resolved font families and the measured space advances.</summary>
    protected void InvalidateFontCaches()
    {
        _proportionalFamilyResolved = false;
        _monospaceFamilyResolved = false;
        _spaceAdvances.Clear();
    }

    /// <summary>The platform monospace default (<c>MonospaceFont</c> empty).</summary>
    protected static string DefaultMonospaceFamily
    {
        get
        {
            var platform = DeviceInfo.Platform;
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
            if (!_monospaceFamilyResolved)
            {
                var resolved = ResolveFontName(MonospaceFontName);
                if (resolved is null)
                {
                    return DefaultMonospaceFamily; // not resolvable yet: retry next time
                }
                _monospaceFamily = resolved;
                _monospaceFamilyResolved = true;
            }
            return _monospaceFamily;
        }

        if (!_proportionalFamilyResolved)
        {
            var resolved = ResolveFontName(ProportionalFontName) ?? ResolveFontName(_style.FontFamily);
            if (resolved is null)
            {
                return string.Empty; // system default; not resolvable yet: retry
            }
            _proportionalFamily = resolved;
            _proportionalFamilyResolved = true;
        }
        return _proportionalFamily;
    }

    /// <summary>
    /// Resolves a font name for the canvas: an app-registered alias is mapped through
    /// MAUI's font registrar to its resource, and on Windows that resource is registered
    /// in the process font table and converted to the font's true DirectWrite family
    /// name (see <see cref="WindowsFontLoader"/>). Returns null when the name is empty
    /// or the handler is not attached yet. Unregistered names are passed through so the
    /// platform can apply its normal fallback.
    /// </summary>
    private string? ResolveFontName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        if (Handler?.MauiContext?.Services.GetService(typeof(IFontRegistrar)) is not IFontRegistrar fontRegistrar)
        {
            return null;
        }

        var resource = fontRegistrar.GetFont(name);
        return WindowsFontLoader.Resolve(resource, name) ?? resource ?? name;
    }

    protected void DrainAndApply()
    {
        var batch = _queue.Drain();
        if (batch.Count == 0)
        {
            return;
        }

        // Forward-only: the new ops continue the sink exactly where the last batch left
        // it — the console's property, kept for the geometry backend.
        _ops.AddRange(batch);
        foreach (var op in batch)
        {
            Apply(op);
        }
        // The region family's deferred layout: one pass per batch, not per op.
        _sink.Flush();
        UpdateHeight();
        Invalidate();
    }

    private void Apply(SharedCoreWriteOp op)
    {
        switch (op.Op)
        {
            case SharedCoreOp.PushFrame:
                _sink.PushFrame(op.Frame);
                break;
            case SharedCoreOp.PopFrame:
                _sink.PopFrame();
                break;
            case SharedCoreOp.Write:
                _sink.Write(op.Text, op.FontStyle, op.Weight, op.Color, op.Monospace, op.Decoration, op.Href, op.Preformatted);
                break;
            case SharedCoreOp.WriteIcon:
                _sink.WriteIcon(op.Icon!.Value, op.Color, op.Href);
                break;
            case SharedCoreOp.WriteCodeHeader:
                _sink.WriteCodeHeader(op.Text);
                break;
            case SharedCoreOp.TableEvent:
                _sink.TableEvent(op.TableEventKind, op.Alignments);
                break;
            case SharedCoreOp.BlankLine:
                _sink.BlankLine();
                break;
            case SharedCoreOp.HorizontalRule:
                _sink.HorizontalRule(op.RuleMaxWidth);
                break;
            case SharedCoreOp.EnsureNewLine:
                _sink.EnsureNewLine();
                break;
            case SharedCoreOp.FinishLine:
                _sink.FinishLine();
                break;
        }
    }

    /// <summary>Drops the recorded write ops (a new stream supersedes the parse).</summary>
    protected void ClearOps() => _ops.Clear();

    /// <summary>Replays the full write stream into a clean sink (reset, resize, remeasure).</summary>
    protected void Rebuild()
    {
        _sink.Reset();
        _sink.SetWidth(_viewWidth);
        foreach (var op in _ops)
        {
            Apply(op);
        }
        // The replay's open region is laid out at the new width before the height update.
        _sink.Flush();
        UpdateHeight();
    }

    protected void UpdateHeight()
    {
        // Grow the view to fit its content so the parent ScrollView can scroll it.
        // Add the renderer's top padding so the scrollable range covers the full drawn
        // extent. The minimum is 400 (matching the initial HeightRequest) so the Win2D
        // rendering surface is never created at a near-zero size that would clip all
        // content.
        double newHeight = Math.Max(_sink.ContentHeight + MarkdownRenderer.TopPadding, 400);
        if (Math.Abs(newHeight - HeightRequest) > 0.5)
        {
            HeightRequest = newHeight;
        }
        OnContentHeightChanged();
        ContentHeightChanged?.Invoke();
    }

    // Measures a text run for the sink. Win2D (DWrite) strips trailing whitespace from
    // text measurements, so the real space advance is added back, derived from a
    // difference measurement that is immune to stripping.
    private float MeasureWidth(string text, FontStyleType fontStyle, int weight, bool monospace)
    {
        var canvas = _drawable.Canvas;
        if (canvas is not null && text.Length > 0)
        {
            var size = (float)_style.TextSize;
#if ANDROID
            if (monospace && UsesAndroidSystemMonospace())
            {
                return AndroidMonospaceText.Measure(text, size, weight, fontStyle, canvas.DisplayScale);
            }
#endif
            var font = new GFont(ResolveFamily(monospace), weight, fontStyle);
            var width = canvas.GetStringSize(text, font, size).Width;

            var trailing = 0;
            for (var i = text.Length - 1; i >= 0 && text[i] == ' '; i--)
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
        return text.Length * avgAdvance * (float)_style.TextSize;
    }

    private float SpaceAdvance(bool monospace, FontStyleType fontStyle, int weight, GFont font, float size)
    {
        var key = (monospace, fontStyle, weight);
        if (!_spaceAdvances.TryGetValue(key, out var advance))
        {
            var canvas = _drawable.Canvas;
            advance = canvas is not null
                ? canvas.GetStringSize("a a", font, size).Width - canvas.GetStringSize("aa", font, size).Width
                : 0.25f * size;
            _spaceAdvances[key] = advance;
        }
        return advance;
    }

    private sealed class CoreViewDrawable : IDrawable
    {
        private readonly CoreViewBase _view;

        public CoreViewDrawable(CoreViewBase view)
        {
            _view = view;
        }

        public ICanvas? Canvas { get; private set; }

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            Canvas = canvas;
            if (!_view._canvasReady)
            {
                // The first layout pass used the per-character fallback: rebuild with the
                // real canvas measurements.
                _view._canvasReady = true;
                _view._spaceAdvances.Clear();
                _view.Rebuild();
                _view.UpdateHeight();
            }

            // Always render from the top — the parent ScrollView handles the offset. The
            // paper fill is the view's Background (white by default), so a transparent
            // background lets the host's own background show through.
            var background = (_view.Background as SolidColorBrush)?.Color ?? Colors.White;
            _view._renderer.Paint(canvas, _view._sink.Lines, _view._viewWidth, (float)_view.Height, 0, background);
        }
    }
}
