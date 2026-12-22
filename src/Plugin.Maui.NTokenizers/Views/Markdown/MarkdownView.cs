using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Graphics;
using NTokenizers.Markdown;
using Plugin.Maui.NTokenizers.Internal;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

// Aliased: the Android implicit usings import both namespaces; the renderer's
// canvas draws the Graphics abstraction.
using IImage = Microsoft.Maui.Graphics.IImage;

/// <summary>
/// Streaming Markdown control for .NET MAUI. Renders Markdown tokens as they stream
/// in, as in an AI chat interface. The control grows vertically with its content
/// (<c>HeightRequest</c> tracks <see cref="CoreViewBase.ContentHeight"/>); scrolling is
/// delegated to a parent <c>ScrollView</c>. During streaming, the parent can watch
/// <see cref="CoreViewBase.ContentHeightChanged"/> to auto-scroll to the bottom (sticky bottom).
///
/// Layout runs on the shared core: the parse thread feeds the full <c>NTokenizers</c>
/// token stream (with metadata) through per-level block contexts, and the contexts write
/// a forward-only stream of write operations that the main thread replays into the
/// frame-stack geometry sink; the sink emits the line geometry the MarkdownRenderer
/// paints. A resize or the first canvas-backed measurement is a new layout pass over the
/// full write stream. The shared <see cref="GraphicsView"/> plumbing (op list, queue,
/// sink, renderer, drawable, fonts, height tracking) lives in <see cref="CoreViewBase"/>;
/// this class owns the Markdown parse lifecycle and the link hit-test.
/// </summary>
public class MarkdownView : CoreViewBase
{
    /// <summary>
    /// Raised when a rendered link is clicked, before the default open. The control opens
    /// the link via <see cref="Launcher"/> regardless — subscribe to react to clicks
    /// (analytics, an in-app browser), not to take them over.
    /// </summary>
    public event EventHandler<LinkClickedEventArgs>? LinkClicked;

    public static readonly BindableProperty StreamProperty =
        BindableProperty.Create(
            nameof(Stream),
            typeof(Stream),
            typeof(MarkdownView),
            null,
            BindingMode.TwoWay,
            propertyChanged: (obj, _, newValue) =>
                ((MarkdownView)obj).OnStreamChanged((Stream?)newValue));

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
            typeof(MarkdownView),
            null,
            propertyChanged: (obj, _, newValue) =>
                ((MarkdownView)obj).OnTextChanged((string?)newValue));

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
            typeof(MarkdownView),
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

    public static readonly BindableProperty CapturedSourceProperty =
        BindableProperty.Create(
            nameof(CapturedSource),
            typeof(string),
            typeof(MarkdownView),
            null,
            BindingMode.OneWayToSource);

    /// <summary>
    /// The Markdown source captured verbatim by the current <see cref="Stream"/>'s
    /// parse (NTokenizers' recording entry point), handed over as a plain string when
    /// the parse reaches end of stream. The render path never reads it: consumers that
    /// need the source itself (a chat history entry, an export) take it through a
    /// OneWayToSource binding — the string's arrival is the parse's completion signal,
    /// there is nothing left to await. Null until the first parse lands.
    /// </summary>
    public string? CapturedSource
    {
        get => (string?)GetValue(CapturedSourceProperty);
        set => SetValue(CapturedSourceProperty, value);
    }

    public static readonly BindableProperty CaptureErrorProperty =
        BindableProperty.Create(
            nameof(CaptureError),
            typeof(string),
            typeof(MarkdownView),
            null,
            BindingMode.OneWayToSource);

    /// <summary>
    /// The current parse's failure message, handed over the same way as
    /// <see cref="CapturedSource"/> when the parse faults. A cancelled parse reports
    /// nothing — the partial answer stays as it streamed. Null while the parse runs.
    /// </summary>
    public string? CaptureError
    {
        get => (string?)GetValue(CaptureErrorProperty);
        set => SetValue(CaptureErrorProperty, value);
    }

    public static readonly BindableProperty FontProperty =
        BindableProperty.Create(
            nameof(Font),
            typeof(string),
            typeof(MarkdownView),
            string.Empty,
            propertyChanged: (obj, _, _) => ((MarkdownView)obj).OnFontChanged());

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
            typeof(MarkdownView),
            string.Empty,
            propertyChanged: (obj, _, _) => ((MarkdownView)obj).OnFontChanged());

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

    protected override string ProportionalFontName => Font;

    protected override string MonospaceFontName => MonospaceFont;

    /// <summary>
    /// The app's image resolver: given an image URL, returns the bitmap (package
    /// files, an authenticated feed, a custom scheme — null = not resolvable). When
    /// set, it wins over <see cref="DownloadImages"/>: an explicit instrument beats
    /// a default toggle. Failures are silent — the icon+label placeholder stands.
    /// </summary>
    public Func<string, Task<IImage?>>? ImageResolver
    {
        get => _images.Resolver;
        set
        {
            _images.Resolver = value;
            // The resolver re-interprets the recorded image ops like the toggle does:
            // a set after the parse (the page wires a switch) replays, and the
            // Rebuild's scan starts the fetches the new mode enables.
            Rebuild();
            Invalidate();
        }
    }

    public static readonly BindableProperty DownloadImagesProperty =
        BindableProperty.Create(
            nameof(DownloadImages),
            typeof(bool),
            typeof(MarkdownView),
            false,
            propertyChanged: (obj, _, newValue) => ((MarkdownView)obj).OnDownloadImagesChanged((bool)newValue));

    /// <summary>
    /// Whether images are fetched over HTTP(S) and rendered as real bitmaps. False
    /// (the default): every image renders as the icon+label fallback and the control
    /// never touches the network. An injected <see cref="ImageResolver"/> wins over
    /// this toggle. Changing it is a new layout pass (the recorded ops are
    /// parse-invariant; the mode is interpreted at layout time — the WrapCode
    /// pattern), and a failed download leaves the placeholder standing.
    /// </summary>
    public bool DownloadImages
    {
        get => (bool)GetValue(DownloadImagesProperty);
        set => SetValue(DownloadImagesProperty, value);
    }

    private void OnDownloadImagesChanged(bool newValue)
    {
        _images.DownloadImages = newValue;
        // The toggle re-interprets the recorded image ops: replay (the Rebuild's
        // scan starts the fetches the new mode enables).
        Rebuild();
        Invalidate();
    }

    public static readonly BindableProperty ImageAlignmentProperty =
        BindableProperty.Create(
            nameof(ImageAlignment),
            typeof(MarkdownImageAlignment),
            typeof(MarkdownView),
            MarkdownImageAlignment.Left,
            propertyChanged: (obj, _, newValue) => ((MarkdownView)obj).OnImageAlignmentChanged((MarkdownImageAlignment)newValue));

    /// <summary>
    /// The horizontal alignment of a block image — an image standing alone on its
    /// line — inside the frame's content box. Convenience for the style's
    /// <see cref="MarkdownStyle.ImageAlignment"/> (the WrapCode pattern): changing
    /// it is a new layout pass. Single-line alignment only — no float semantics;
    /// inline images never align.
    /// </summary>
    public MarkdownImageAlignment ImageAlignment
    {
        get => (MarkdownImageAlignment)GetValue(ImageAlignmentProperty);
        set => SetValue(ImageAlignmentProperty, value);
    }

    private void OnImageAlignmentChanged(MarkdownImageAlignment newValue)
    {
        // The alignment is layout policy the sink reads from the style; the replay
        // re-offsets the block images at the new alignment.
        Style.ImageAlignment = newValue;
        Rebuild();
        Invalidate();
    }

    // The press/release tracking (and the pan arbitration around it) lives in the
    // shared base — the click semantics ride its OnPointerClick hook.
    protected override void OnPointerClick(Microsoft.Maui.Graphics.Point position)
    {
        // The code header's copy button wins over the link hit-test: an icon click
        // copies the rendered code, it never opens a URI. The strip is viewport-fixed
        // chrome, so the icon hit-test needs no offset math.
        var headerIndex = HitTestCopyIcon(position.X, position.Y);
        if (headerIndex >= 0)
        {
            CopyRenderedCode(headerIndex);
            return;
        }

        var href = HitTestLink(position.X, position.Y);
        if (href is null || !Uri.TryCreate(href, UriKind.Absolute, out var uri))
        {
            return;
        }

        LinkClicked?.Invoke(this, new LinkClickedEventArgs(uri));
        TryOpen(uri);
    }

    /// <summary>
    /// Finds the code header copy icon under a view-space point: the sink-stamped rect
    /// (the same coordinates the renderer paints with, top padding applied — the parent
    /// ScrollView scrolls, the view never does). Returns the header line's index, or -1.
    /// </summary>
    private int HitTestCopyIcon(double x, double y)
    {
        var lines = _sink.Lines;
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].CodeHeader is not { } header)
            {
                continue;
            }

            var iconY = header.IconY + MarkdownRenderer.TopPadding;
            if (x >= header.IconX && x <= header.IconX + header.IconSize &&
                y >= iconY && y <= iconY + header.IconSize)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Copies the code rendered under the header at <paramref name="headerIndex"/>: the
    /// text of the lines of the band run below it, joined as source lines — a wrap
    /// continuation (the sink split a run that no longer fit) joins without a newline.
    /// A click mid-stream copies what has rendered so far; clipboard failures are
    /// silent, like <see cref="TryOpen"/>.
    /// </summary>
    private void CopyRenderedCode(int headerIndex)
    {
        var text = CodeTextCollector.Collect(_sink.Lines, headerIndex);
        if (text.Length == 0)
        {
            return;
        }

        try
        {
            _ = Clipboard.Default.SetTextAsync(text);
        }
        catch
        {
            // SetTextAsync can throw synchronously when the platform handler is absent.
        }
    }

    /// <summary>
    /// Finds the link href painted under a view-space point: the sink's line geometry
    /// in the same coordinates the renderer paints with (top-aligned, the renderer's
    /// top padding applied — the parent ScrollView scrolls, the view never does). A
    /// pan-group line paints translated by the group's offset: the hit x moves back
    /// into content coordinates, and content left of the group's clipped edge is no
    /// hit — links and image-fallback icons inside pan-able content stay clickable.
    /// </summary>
    private string? HitTestLink(double x, double y)
    {
        foreach (var line in _sink.Lines)
        {
            var lineTop = line.Y + MarkdownRenderer.TopPadding;
            if (y < lineTop || y > lineTop + line.Height)
            {
                continue;
            }

            var hitX = x;
            if (line.PanGroupId > 0)
            {
                if (x < line.ContentX)
                {
                    continue; // clipped away: nothing of the line paints here
                }

                hitX = x + GetPanOffset(line.PanGroupId);
            }

            // A table region: the whole table is this one line — the hit-test walks the
            // stamped cell lines with the same coordinate math the renderer paints with.
            if (line.Table is { } table)
            {
                foreach (var row in table.Rows)
                {
                    foreach (var cell in row.Cells)
                    {
                        foreach (var cellLine in cell.Lines)
                        {
                            var cellLineTop = lineTop + cellLine.Y;
                            if (y < cellLineTop || y > cellLineTop + cellLine.Height)
                            {
                                continue;
                            }
                            foreach (var seg in cellLine.Segments)
                            {
                                if (seg.Href is null)
                                {
                                    continue;
                                }
                                var segX = line.ContentX + cell.X + cellLine.X + seg.X;
                                if (hitX >= segX && hitX <= segX + seg.Width)
                                {
                                    return seg.Href;
                                }
                            }
                        }
                    }
                }
                continue;
            }

            foreach (var seg in line.Segments)
            {
                if (seg.Href is null)
                {
                    continue;
                }

                var segX = line.ContentX + seg.X;
                if (hitX >= segX && hitX <= segX + seg.Width)
                {
                    return seg.Href;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The default open: a URI the platform cannot launch (no handler for the scheme,
    /// no mail app) fails silently — a control must not crash on a click.
    /// </summary>
    private static void TryOpen(Uri uri)
    {
        try
        {
            _ = Launcher.OpenAsync(uri);
        }
        catch
        {
            // OpenAsync can throw synchronously for an unlaunchable URI.
        }
    }

    private void OnTextChanged(string? newText)
    {
        if (newText is null)
        {
            Stream = null;
        }
        else
        {
            // The string convenience round-trips through UTF-8 — Encoding is the
            // byte-stream contract, and a string carries no bytes.
            Stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(newText));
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
        InvalidateFontCaches();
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

    private void OnStreamChanged(Stream? newStream)
    {
        _parseCts?.Cancel();
        _parseCts?.Dispose();
        _parseCts = null;
        _queue.Clear();
        ClearOps();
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
        _parseCts = new CancellationTokenSource();
        var token = _parseCts.Token;
        // The encoding is read once, at parse start (on the main thread, before the
        // parse task): a change mid-parse belongs to the next parse.
        var encoding = Encoding;
        SetValue(IsStreamingProperty, true);
        // The root context dispatches the root-level tokens; block sub-documents
        // recurse into child contexts (the frame stack is per-parse, never shared).
        var root = new SharedCoreContext(_queue, Style);
        // A new parse starts from a clean slate: the previous parse's outcome (if any)
        // must not be re-delivered.
        CapturedSource = null;
        CaptureError = null;
        // The parse is the recording entry point: it captures the source verbatim as
        // it reads. The outcome is handed over as plain bindable strings when the
        // parse ends — the string's arrival is the completion signal, there is
        // nothing left to await. A cancelled parse reports nothing.
        _ = Task.Run(async () =>
        {
            string source;
            try
            {
                var tokenizer = MarkdownTokenizer.Create();
                source = await tokenizer
                    .ParseAndReturnSourceAsync(stream, encoding, token, root.WriteTokenAsync)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Dispatcher.Dispatch(() =>
                {
                    CaptureError = ex.Message;
                    SetValue(IsStreamingProperty, false);
                });
                return;
            }

            Dispatcher.Dispatch(() =>
            {
                CapturedSource = source;
                SetValue(IsStreamingProperty, false);
            });
        }, token);
    }
}
