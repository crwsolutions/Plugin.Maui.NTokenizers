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

    // The pan offsets per pan-group id (view-held, clamped after every flush/rebuild —
    // replay is deterministic, so ids line up and an offset survives resize and font
    // change) and the per-group max pan (the widest stamped intrinsic width minus the
    // viewport, floored at 0 — refreshed on the same beats). Mid-stream growth keeps
    // the offset: the viewport position is relative to the group's left edge, which
    // never moves.
    private readonly Dictionary<int, float> _panOffsets = [];
    private readonly Dictionary<int, float> _panMaxOffsets = [];

    // The pointer-gesture state (press inside an overflowing pan group -> the dominant
    // axis of the first significant move wins: horizontal pans the group, vertical
    // leaves the gesture to the parent ScrollView).
    private Microsoft.Maui.Graphics.Point _pointerPress;
    private int _pressedPanGroup;     // The group under the press (0 = none / not panning).
    private float _panStartOffset;    // The group's offset at press.
    private bool _panning;            // A pan started this gesture (the release is a drag).

    // Assembly-scoped (private protected): the plumbing types are internal, and the
    // derived hosts (MarkdownView, CodeViewBase) live in this assembly.
    private protected CancellationTokenSource? _parseCts;
    private float _viewWidth;
    private bool _canvasReady;
    private protected readonly SharedCoreSink _sink;
    private protected readonly SharedCoreOpQueue _queue;

    // The image store (URL-keyed bitmap cache + fetch modes): owned by the host,
    // handed to the sink so an image op's rendering is decided at layout time.
    private protected readonly ImageStore _images;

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

    public static readonly BindableProperty ForegroundProperty =
        BindableProperty.Create(
            nameof(Foreground),
            typeof(Color),
            typeof(CoreViewBase),
            null,
            propertyChanged: (obj, _, newValue) => ((CoreViewBase)obj).OnForegroundChanged((Color?)newValue));

    /// <summary>
    /// Convenience for the style's <see cref="MarkdownStyle.Foreground"/> — the default
    /// text color — set straight from XAML (<c>Foreground="White"</c>,
    /// <c>Foreground="#FFFFFF"</c>) without constructing a <see cref="MarkdownStyle"/>.
    /// Null (the default): the style keeps its own default (black). Like every token
    /// color it is captured at parse write time, so it belongs to the pre-content
    /// setup — a XAML attribute lands well ahead of any binding-driven parse; a change
    /// mid-stream recolors only the tokens written after it. Assigning a whole
    /// <see cref="Style"/> instance replaces the style the value was written into.
    /// </summary>
    public Color? Foreground
    {
        get => (Color?)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    private void OnForegroundChanged(Color? newValue)
    {
        // Color-only, no layout impact: no rebuild — the tokens written from here on
        // resolve through the style and pick the new color up on their drain.
        if (newValue is not null)
        {
            _style.Foreground = newValue;
        }
    }

    public static readonly BindableProperty WrapCodeProperty =
        BindableProperty.Create(
            nameof(WrapCode),
            typeof(bool),
            typeof(CoreViewBase),
            false,
            propertyChanged: (obj, _, newValue) => ((CoreViewBase)obj).OnWrapCodeChanged((bool)newValue));

    /// <summary>
    /// Whether wide block-level pre content (fenced/indented code, the standalone code
    /// views) wraps instead of panning horizontally. False (the default): one source
    /// line is one laid-out line at its intrinsic width and an over-wide block pans.
    /// True: the content wraps at prose granularity — word wrap, and a word wider than
    /// the line breaks mid-word at the wrap boundary. Changing it is a new layout
    /// pass: the recorded ops are parse-invariant and the mode is interpreted at
    /// layout time (the frames stay declared; only the wide-content handling flips).
    /// Tables are unaffected.
    /// </summary>
    public bool WrapCode
    {
        get => (bool)GetValue(WrapCodeProperty);
        set => SetValue(WrapCodeProperty, value);
    }

    private void OnWrapCodeChanged(bool newValue)
    {
        // The mode lives on the style the sink and the recipes read; the replay
        // re-interprets the recorded ops at the new mode.
        _style.WrapCode = newValue;
        Rebuild();
        Invalidate();
    }

    public static readonly BindableProperty EncodingProperty =
        BindableProperty.Create(
            nameof(Encoding),
            typeof(System.Text.Encoding),
            typeof(CoreViewBase),
            System.Text.Encoding.UTF8);

    /// <summary>
    /// The encoding the parse decodes the <c>Stream</c>'s bytes with (both view
    /// families). UTF-8 (the default). Read once at parse start — the stream is
    /// consumed with it — so a change while a parse runs takes effect on the next
    /// parse (re-assigning <c>Stream</c>/<c>Text</c>/<c>Source</c>): streams cannot
    /// be rewound. The string conveniences (<c>Text</c>/<c>Source</c>) carry no
    /// bytes and always round-trip through UTF-8; this is the byte-stream
    /// contract. XAML cannot carry an <see cref="System.Text.Encoding"/> value
    /// (no type converter) — set it from code or bind it.
    /// </summary>
    public System.Text.Encoding Encoding
    {
        get => (System.Text.Encoding)GetValue(EncodingProperty);
        set => SetValue(EncodingProperty, value ?? System.Text.Encoding.UTF8);
    }

    protected CoreViewBase()
    {
        _renderer = new MarkdownRenderer(_style, ResolveFamily, UsesAndroidSystemMonospace);
        _dispatcher = Dispatcher;
        _images = new ImageStore(_dispatcher);
        _sink = new SharedCoreSink(_style, MeasureWidth, _images);
        _drawable = new CoreViewDrawable(this);
        Drawable = _drawable;
        _queue = new SharedCoreOpQueue(_dispatcher, DrainAndApply);

        // Start with a reasonable default height so the Win2D rendering surface is
        // created at a size that can hold content. The surface is only resized when
        // the platform handler observes a size change; setting HeightRequest before
        // the first paint ensures the surface is created at a useful size.
        HeightRequest = 400;
        // The view grows with its content and is hosted in a parent ScrollView; with
        // the platform default (Fill) a content height below the viewport stretches
        // or centers the view and pushes the text down. Start keeps the content
        // pinned to the top. An explicit XAML value still wins — it is applied after
        // the constructor.
        VerticalOptions = LayoutOptions.Start;
        Background = new SolidColorBrush(Colors.White);

        // Pointer handling lives in the shared base: the click semantics (MarkdownView's
        // copy icon and link hit-tests) ride the same press/release tracking as the
        // horizontal pan of overflowing pan groups. The recognizer only reads positions
        // while the gesture is undecided (MAUI itself attaches one per element for the
        // PointerOver visual state), so the parent ScrollView keeps scrolling until a
        // pan claims the gesture for its remainder (TryClaimPointer).
        var pointer = new PointerGestureRecognizer();
        pointer.PointerPressed += OnPointerPressed;
        pointer.PointerMoved += OnPointerMoved;
        pointer.PointerReleased += OnPointerReleased;
        // The pointer left the view (released outside it, or a hover that never
        // pressed): the gesture is not this view's — drop the tracking so a later
        // hover cannot pick up a stale press.
        pointer.PointerExited += (_, _) => { _pressedPanGroup = 0; _panning = false; ReleasePointerClaim(); };
        GestureRecognizers.Add(pointer);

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
            SharedCoreOps.Apply(_sink, op);
        }
        // The region family's deferred layout: one pass per batch, not per op.
        _sink.Flush();
        ClampPanOffsets();
        UpdateHeight();
        Invalidate();
        ScanForImages();
    }

    /// <summary>Drops the recorded write ops (a new stream supersedes the parse).</summary>
    protected void ClearOps()
    {
        _ops.Clear();
        // The pan offsets belong to the dropped document's groups; a new parse's
        // groups start at 0.
        _panOffsets.Clear();
        _panMaxOffsets.Clear();
        // The image cache is per-parse too, and the generation bump drops the old
        // parse's in-flight arrivals when they land.
        _images.Clear();
    }

    /// <summary>Replays the full write stream into a clean sink (reset, resize, remeasure).</summary>
    protected void Rebuild()
    {
        _sink.Reset();
        _sink.SetWidth(_viewWidth);
        foreach (var op in _ops)
        {
            SharedCoreOps.Apply(_sink, op);
        }
        // The replay's open region is laid out at the new width before the height update.
        _sink.Flush();
        // The replay is deterministic — the group ids line up — so the held offsets
        // survive, clamped to the new geometry.
        ClampPanOffsets();
        UpdateHeight();
        ScanForImages();
    }

    // -- Image fetch orchestration ------------------------------------------------------

    /// <summary>
    /// After every drain batch and every replay: scan the laid-out lines for image
    /// segments the store has not resolved yet and ensure each one's URL is loading.
    /// Inert when no fetch mode is on (the default renders the fallback and never
    /// touches the network) — table cells never carry image segments (their content
    /// rides the region stamp), so cell images are never fetched.
    /// </summary>
    private void ScanForImages()
    {
        if (!_images.Enabled)
        {
            return;
        }

        foreach (var line in _sink.Lines)
        {
            foreach (var seg in line.Segments)
            {
                if (seg.ImageUrl is { } url && seg.Image is null)
                {
                    _images.EnsureLoaded(url, OnImageArrived);
                }
            }
        }
    }

    /// <summary>
    /// A bitmap landed (dispatcher, generation-checked by the store): one full
    /// replay re-stamps every image segment from the now-warm cache — the existing
    /// resize machinery carries the new heights, cursor positions and the parent
    /// ScrollView's auto-scroll (UpdateHeight ends the Rebuild).
    /// </summary>
    private void OnImageArrived()
    {
        Rebuild();
        Invalidate();
    }

    protected void UpdateHeight()
    {
        // Grow the view to fit its content so the parent ScrollView can scroll it.
        // Add the renderer's top padding so the scrollable range covers the full drawn
        // extent. The height is purely content-driven: the constructor's initial
        // HeightRequest (400) only stands until the first content lands, and a short
        // view shrinks to its content — the Win2D surface resizes with it, and the
        // content always fits (the height IS the content plus padding).
        double newHeight = _sink.ContentHeight + MarkdownRenderer.TopPadding;
        if (Math.Abs(newHeight - HeightRequest) > 0.5)
        {
            HeightRequest = newHeight;
        }
        OnContentHeightChanged();
        ContentHeightChanged?.Invoke();
    }

    // -- Horizontal pan (pan groups) ---------------------------------------------------

    /// <summary>
    /// A release farther than this from its press is a drag (a scroll or a pan), not
    /// a click.
    /// </summary>
    private const float MaxClickDistance = 6f;

    /// <summary>
    /// The first significant move decides the gesture's axis (a feel decision to
    /// validate on device): below this travel the move is ignored; at or above it the
    /// dominant axis wins — horizontal pans the group, vertical belongs to the parent
    /// ScrollView.
    /// </summary>
    private const float PanAxisThreshold = 8f;

    /// <summary>
    /// The pan-group offset the renderer translates a group's lines by (0 when the
    /// group holds no offset — the common case).
    /// </summary>
    private protected float GetPanOffset(int groupId) =>
        _panOffsets.TryGetValue(groupId, out var offset) ? offset : 0f;

    /// <summary>
    /// Refreshes the per-group max pan (the widest stamped intrinsic width minus the
    /// viewport, floored at 0) and clamps every held offset to it: an offset survives
    /// resize, font change and replay (the ids are deterministic), a group that no
    /// longer overflows sits back at 0. Mid-stream growth keeps the offset — the
    /// viewport position is relative to the group's left edge, which never moves.
    /// </summary>
    private void ClampPanOffsets()
    {
        var hasStamps = false;
        foreach (var line in _sink.Lines)
        {
            if (line.PanGroupId > 0)
            {
                hasStamps = true;
                break;
            }
        }

        if (!hasStamps)
        {
            // The mechanism stays inert: no pan-group line, nothing held.
            _panOffsets.Clear();
            _panMaxOffsets.Clear();
            return;
        }

        _panMaxOffsets.Clear();
        foreach (var line in _sink.Lines)
        {
            if (line.PanGroupId <= 0)
            {
                continue;
            }

            _panMaxOffsets.TryGetValue(line.PanGroupId, out var max);
            if (line.PanIntrinsicWidth > max)
            {
                _panMaxOffsets[line.PanGroupId] = line.PanIntrinsicWidth;
            }
        }

        foreach (var key in _panMaxOffsets.Keys)
        {
            _panMaxOffsets[key] = MathF.Max(0f, _panMaxOffsets[key] - _viewWidth);
        }

        foreach (var key in _panOffsets.Keys)
        {
            var max = _panMaxOffsets.TryGetValue(key, out var m) ? m : 0f;
            _panOffsets[key] = Math.Clamp(_panOffsets[key], 0f, max);
        }
    }

    private void OnPointerPressed(object? sender, PointerEventArgs e)
    {
        _panning = false;
        _pressedPanGroup = 0;
        if (e.GetPosition(this) is not { } position)
        {
            return;
        }

        _pointerPress = position;

        // A press inside an overflowing group's rect starts pan tracking; anywhere
        // else the gesture is the parent's (scroll) or a plain click.
        var group = HitTestPanGroup(position);
        if (group > 0)
        {
            _pressedPanGroup = group;
            _panStartOffset = GetPanOffset(group);
        }
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_pressedPanGroup <= 0 || e.GetPosition(this) is not { } position)
        {
            return;
        }

        var dx = (float)(position.X - _pointerPress.X);
        var dy = (float)(position.Y - _pointerPress.Y);

        if (!_panning)
        {
            if (MathF.Max(MathF.Abs(dx), MathF.Abs(dy)) < PanAxisThreshold)
            {
                return; // not significant yet
            }

            if (MathF.Abs(dx) <= MathF.Abs(dy))
            {
                // Vertical wins: the gesture belongs to the parent ScrollView —
                // nothing of it is this view's, for the remainder.
                _pressedPanGroup = 0;
                return;
            }

            _panning = true;
            TryClaimPointer(e);
        }

        var max = _panMaxOffsets.TryGetValue(_pressedPanGroup, out var m) ? m : 0f;
        var offset = Math.Clamp(_panStartOffset - dx, 0f, max);
        if (MathF.Abs(offset - GetPanOffset(_pressedPanGroup)) > 0.01f)
        {
            _panOffsets[_pressedPanGroup] = offset;
            Invalidate();
        }
    }

    private void OnPointerReleased(object? sender, PointerEventArgs e)
    {
        var wasPanning = _panning;
        _panning = false;
        _pressedPanGroup = 0;
        ReleasePointerClaim();

        if (wasPanning || e.GetPosition(this) is not { } release)
        {
            return; // a pan, not a click
        }

        var dx = release.X - _pointerPress.X;
        var dy = release.Y - _pointerPress.Y;
        if (dx * dx + dy * dy > MaxClickDistance * MaxClickDistance)
        {
            return; // a drag, not a click
        }

        OnPointerClick(release);
    }

    /// <summary>
    /// Raised for a click: a press/release within the click tolerance that did not pan.
    /// The derived controls hit-test what was clicked (MarkdownView: the copy icon,
    /// the links).
    /// </summary>
    protected virtual void OnPointerClick(Microsoft.Maui.Graphics.Point position)
    {
    }

    /// <summary>
    /// The overflowing pan group under a view-space point (0 = none): a pan-group
    /// line whose box carries the point, from its content edge rightward, while the
    /// group overflows (its widest stamped line exceeds the viewport).
    /// </summary>
    private int HitTestPanGroup(Microsoft.Maui.Graphics.Point position)
    {
        foreach (var line in _sink.Lines)
        {
            if (line.PanGroupId <= 0)
            {
                continue;
            }

            var lineTop = line.Y + MarkdownRenderer.TopPadding;
            if (position.Y < lineTop || position.Y > lineTop + line.Height || position.X < line.ContentX)
            {
                continue;
            }

            return _panMaxOffsets.TryGetValue(line.PanGroupId, out var max) && max > 0f
                ? line.PanGroupId
                : 0;
        }

        return 0;
    }

    /// <summary>
    /// Claims the pointer for the gesture's remainder once a pan started, so the parent
    /// ScrollView stops reacting to it: the dy component of a horizontal drag must not
    /// scroll the document, and a vertical wobble must not steal the pan (Android's
    /// ScrollView intercepts on the first move whose vertical drift passes the touch
    /// slop — no dx comparison — cancelling the gesture mid-drag). Best-effort, one
    /// projection per platform; a failed claim leaves the move tracking to plain
    /// hit-test delivery.
    /// </summary>
    private void TryClaimPointer(PointerEventArgs e)
    {
#if WINDOWS
        try
        {
            if (e.PlatformArgs is PlatformPointerEventArgs { PointerRoutedEventArgs: { } args })
            {
                var element = e.PlatformArgs.Sender as Microsoft.UI.Xaml.UIElement
                    ?? Handler?.PlatformView as Microsoft.UI.Xaml.UIElement;
                if (element is not null)
                {
                    element.CapturePointer(args.Pointer);
                    _capturedElement = element;
                    _capturedPointer = args.Pointer;
                }
            }
        }
        catch
        {
            // Capture is best-effort; the pan keeps working through hit-test delivery.
        }
#endif
#if ANDROID
        // The native touch pipeline: ask every ancestor ViewGroup (up to the
        // ScrollView) not to intercept the rest of this gesture. The flag lives on the
        // intercepting groups and the call propagates up the parent chain
        // (ViewParent.requestDisallowInterceptTouchEvent — View has no method of its
        // own, so the call starts at the platform view's parent); the platform clears
        // it on the next ACTION_DOWN anyway (ViewGroup.resetTouchState), and the
        // release mirrors the contract. iOS has no projection: the enclosing
        // UIScrollView would take the pan.
        if (Handler?.PlatformView is Android.Views.View { Parent: { } parent })
        {
            parent.RequestDisallowInterceptTouchEvent(true);
        }
#endif
    }

    private void ReleasePointerClaim()
    {
#if WINDOWS
        if (_capturedElement is null || _capturedPointer is null)
        {
            return;
        }

        try
        {
            _capturedElement.ReleasePointerCapture(_capturedPointer);
        }
        catch
        {
            // The platform releases the capture on pointer up in the common paths.
        }

        _capturedElement = null;
        _capturedPointer = null;
#endif
#if ANDROID
        if (Handler?.PlatformView is Android.Views.View { Parent: { } parent })
        {
            parent.RequestDisallowInterceptTouchEvent(false);
        }
#endif
    }

#if WINDOWS
    private Microsoft.UI.Xaml.UIElement? _capturedElement;
    private Microsoft.UI.Xaml.Input.Pointer? _capturedPointer;
#endif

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
                return AndroidText.Measure(text, size, weight, fontStyle, canvas.DisplayScale);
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
            _view._renderer.Paint(canvas, _view._sink.Lines, _view._viewWidth, (float)_view.Height, 0, background, _view.GetPanOffset);
        }
    }
}
