using System.Text;
using Plugin.Maui.NTokenizers.Internal;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Base for the per-language standalone code views (<c>CSharpView</c> … <c>YamlView</c>):
/// a source rendered with the language's token coloring, on the shared rendering core
/// (the same <see cref="CoreViewBase"/> plumbing <see cref="MarkdownView"/> uses) but
/// without any block frame — the view shows one language's source, nothing else.
///
/// <para>
/// <see cref="Stream"/> is the source of truth: the parse consumes the stream token by
/// token, so content that grows over time (a chunked pump, an AI response) renders as it
/// arrives. <see cref="Source"/> is the string convenience: setting it replaces the
/// stream with a memory stream over the text. Setting either cancels the in-flight parse,
/// clears the queue and the op list and re-parses everything (the <see cref="MarkdownView"/>
/// pattern); incrementally appending to a rendered <see cref="Source"/> string is not
/// supported in v1 — streaming content goes through <see cref="Stream"/>.
/// </para>
/// </summary>
public abstract class CodeViewBase : CoreViewBase
{
    public static readonly BindableProperty StreamProperty =
        BindableProperty.Create(
            nameof(Stream),
            typeof(Stream),
            typeof(CodeViewBase),
            null,
            propertyChanged: (obj, _, newValue) =>
                ((CodeViewBase)obj).OnStreamChanged((Stream?)newValue));

    /// <summary>
    /// The source code as a <see cref="Stream"/>. The parse consumes the stream as it
    /// grows, so content arriving over time renders token by token. Setting a new stream
    /// cancels the previous parse, clears the view and starts a new parse on a background
    /// task. Use <see cref="Source"/> to bind a <c>string</c> from a ViewModel.
    /// </summary>
    public Stream? Stream
    {
        get => (Stream?)GetValue(StreamProperty);
        set => SetValue(StreamProperty, value);
    }

    public static readonly BindableProperty SourceProperty =
        BindableProperty.Create(
            nameof(Source),
            typeof(string),
            typeof(CodeViewBase),
            null,
            propertyChanged: (obj, _, newValue) =>
                ((CodeViewBase)obj).OnSourceChanged((string?)newValue));

    /// <summary>
    /// The source code to render, as a string. Setting it replaces the <see cref="Stream"/>
    /// with a memory stream over the text — cancelling any in-flight parse and re-parsing
    /// everything. For content that arrives over time, bind a <see cref="Stream"/> instead.
    /// </summary>
    public string? Source
    {
        get => (string?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public static readonly BindableProperty MonospaceFontProperty =
        BindableProperty.Create(
            nameof(MonospaceFont),
            typeof(string),
            typeof(CodeViewBase),
            string.Empty,
            propertyChanged: (obj, _, _) => ((CodeViewBase)obj).OnMonospaceFontChanged());

    /// <summary>
    /// The monospace font family the source runs use: the name of a font the app author
    /// registered through the MAUI font collection (such as "Fira Code"), or a plain
    /// platform family name. Empty (the default) means the platform monospace default.
    /// A name that is not registered does not throw — the platform resolves it with a
    /// silent fallback. Changing it rebuilds the layout with the new font's metrics.
    /// </summary>
    public string MonospaceFont
    {
        get => (string)GetValue(MonospaceFontProperty);
        set => SetValue(MonospaceFontProperty, value ?? string.Empty);
    }

    protected override string MonospaceFontName => MonospaceFont;

    /// <summary>
    /// Parses <paramref name="stream"/> — decoded with <paramref name="encoding"/>,
    /// the view's <c>Encoding</c> bindable read once at parse start — with the language
    /// tokenizer and writes the runs to the view's shared writer (monospace runs in the
    /// registry style's role colors). The base closes the final line after the parse
    /// completes — the last line may lack its trailing newline.
    /// </summary>
    protected abstract Task RunParseAsync(Stream stream, Encoding encoding, CancellationToken cancellationToken);

    private void OnSourceChanged(string? newSource)
    {
        // The string convenience round-trips through UTF-8 — Encoding is the
        // byte-stream contract, and a string carries no bytes.
        Stream = string.IsNullOrEmpty(newSource)
            ? null
            : new MemoryStream(System.Text.Encoding.UTF8.GetBytes(newSource));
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
        Invalidate();
    }

    private void StartParse(Stream stream)
    {
        _parseCts = new CancellationTokenSource();
        var token = _parseCts.Token;
        // The encoding is read once, at parse start (on the main thread, before the
        // parse task): a change mid-parse belongs to the next parse.
        var encoding = Encoding;

        // The pan frame: the standalone code views own no block frame, but their
        // content is pre content like any code block — the frame stamps the pan group
        // (the sink does not wrap while it is active, unless the style's WrapCode
        // reinterprets it and wraps the content at prose granularity; an over-wide
        // source line pans instead of running off the edge). Pushed before the parse writes and popped
        // after the final line, so the replay handles it like any recipe frame.
        _queue.PushFrame(PanFrame);

        _ = Task.Run(async () =>
        {
            try
            {
                await RunParseAsync(stream, encoding, token);
            }
            catch (OperationCanceledException)
            {
                return; // a newer stream superseded this parse
            }

            if (token.IsCancellationRequested)
            {
                return; // a newer stream superseded this parse — leave its frame alone
            }

            // Close the final line (it may lack its trailing newline) and pop the pan
            // frame. Enqueued after every parse write, so the drain applies them last.
            _queue.FinishLine();
            _queue.PopFrame();
        }, token);
    }

    /// <summary>
    /// The pan frame the parse runs inside (width 0, no bar, no band): the standalone
    /// code view's content is the whole viewport — the frame only carries the pan-group
    /// stamp (no wrapping; horizontal pan for over-wide source lines). WrapCode
    /// reinterprets the frame at layout time: the frame stays declared, the content
    /// wraps like prose.
    /// </summary>
    private static readonly FrameSpec PanFrame = new(Width: 0f, ContributesBarLevel: false, IsPanGroup: true);

    /// <summary>
    /// A font changed: the resolved family and the measured space advances are stale and
    /// the layout is a new pass over the full write stream.
    /// </summary>
    private void OnMonospaceFontChanged()
    {
        InvalidateFontCaches();
        Rebuild();
        Invalidate();
    }
}
