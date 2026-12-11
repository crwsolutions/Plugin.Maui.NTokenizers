using System.Text;
using Microsoft.Maui.ApplicationModel;
using NTokenizers.Markdown;
using Plugin.Maui.NTokenizers.Internal;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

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

    // The source captured by the current parse; replaced on every new Stream.
    private Task<string> _sourceTask = Task.FromResult(string.Empty);

    /// <summary>
    /// The Markdown source of the current <see cref="Stream"/>, captured verbatim by
    /// the parse as it reads the stream (NTokenizers' recording entry point). The task
    /// completes with the full source when the parse reaches end of stream and cancels
    /// with the parse when the stream is replaced. The render path never reads the
    /// captured text: consumers that need the source itself (a chat history entry, an
    /// export) await this instead of buffering the stream beside the control.
    /// </summary>
    public Task<string> SourceTask => _sourceTask;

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

    public MarkdownView()
    {
        // Link clicks: the pointer recognizer only reads positions — it never captures
        // the pointer (MAUI itself attaches one per element for the PointerOver visual
        // state), so the parent ScrollView keeps scrolling.
        var pointer = new PointerGestureRecognizer();
        pointer.PointerPressed += OnPointerPressed;
        pointer.PointerReleased += OnPointerReleased;
        GestureRecognizers.Add(pointer);
    }

    // A release farther than this from its press is a drag (a scroll), not a click.
    private const float MaxClickDistance = 6f;

    private Microsoft.Maui.Graphics.Point _pointerPress;

    private void OnPointerPressed(object? sender, PointerEventArgs e)
    {
        if (e.GetPosition(this) is { } position)
        {
            _pointerPress = position;
        }
    }

    private void OnPointerReleased(object? sender, PointerEventArgs e)
    {
        if (e.GetPosition(this) is not { } release)
        {
            return;
        }

        var dx = release.X - _pointerPress.X;
        var dy = release.Y - _pointerPress.Y;
        if (dx * dx + dy * dy > MaxClickDistance * MaxClickDistance)
        {
            return; // a drag, not a click
        }

        // The code header's copy button wins over the link hit-test: an icon click
        // copies the rendered code, it never opens a URI.
        var headerIndex = HitTestCopyIcon(release.X, release.Y);
        if (headerIndex >= 0)
        {
            CopyRenderedCode(headerIndex);
            return;
        }

        var href = HitTestLink(release.X, release.Y);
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
        var lines = _sink.Lines;
        var header = lines[headerIndex].CodeHeader!;
        var sb = new StringBuilder();
        for (var j = headerIndex + 1; j < lines.Count && lines[j].Bands.Count > 0; j++)
        {
            if (sb.Length > 0 && !lines[j].IsWrapContinuation)
            {
                sb.Append('\n');
            }
            foreach (var seg in lines[j].Segments)
            {
                sb.Append(seg.Text);
            }
        }

        var text = sb.ToString();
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
    /// top padding applied — the parent ScrollView scrolls, the view never does).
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
                                if (x >= segX && x <= segX + seg.Width)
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
                if (x >= segX && x <= segX + seg.Width)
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
        SetValue(IsStreamingProperty, true);
        // The root context dispatches the root-level tokens; block sub-documents
        // recurse into child contexts (the frame stack is per-parse, never shared).
        var root = new SharedCoreContext(_queue, Style);
        // The parse is the recording entry point: it captures the source verbatim as
        // it reads, surfaced through SourceTask. The task now runs to completion
        // before IsStreaming flips (it used to be dropped, flipping immediately).
        _sourceTask = Task.Run(async () =>
        {
            try
            {
                var tokenizer = MarkdownTokenizer.Create();
                return await tokenizer
                    .ParseAndReturnSourceAsync(stream, Encoding.UTF8, token, root.WriteTokenAsync)
                    .ConfigureAwait(false);
            }
            finally
            {
                if (!token.IsCancellationRequested)
                {
                    Dispatcher.Dispatch(() => SetValue(IsStreamingProperty, false));
                }
            }
        }, token);
    }
}
