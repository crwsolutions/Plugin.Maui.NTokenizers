using System.Text;
using Plugin.Maui.NTokenizers.Internal;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Base for the per-language standalone code views (<c>CSharpView</c> … <c>YamlView</c>):
/// a whole source string rendered with the language's token coloring, on the shared
/// rendering core (the same <see cref="CoreViewBase"/> plumbing <see cref="MarkdownView"/>
/// uses) but without any block frame — the view shows one language's source, nothing else.
///
/// <para>
/// <see cref="Source"/> is the whole string: re-setting it cancels the in-flight parse,
/// clears the queue and the op list and re-parses everything (the <see cref="MarkdownView.Text"/>
/// pattern). Incrementally appending to a rendered source is not supported in v1.
/// </para>
/// </summary>
public abstract class CodeViewBase : CoreViewBase
{
    public static readonly BindableProperty SourceProperty =
        BindableProperty.Create(
            nameof(Source),
            typeof(string),
            typeof(CodeViewBase),
            null,
            propertyChanged: (obj, _, newValue) =>
                ((CodeViewBase)obj).OnSourceChanged((string?)newValue));

    /// <summary>
    /// The source code to render. The whole string — re-setting it cancels the current
    /// parse and re-parses everything on a background task.
    /// </summary>
    public string? Source
    {
        get => (string?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    /// <summary>
    /// Parses <paramref name="stream"/> with the language tokenizer and writes the runs
    /// to the view's shared writer (monospace runs in the registry style's role colors).
    /// The base closes the final line after the parse completes — the last line may lack
    /// its trailing newline.
    /// </summary>
    protected abstract Task RunParseAsync(Stream stream, CancellationToken cancellationToken);

    private void OnSourceChanged(string? newSource)
    {
        ParseCts?.Cancel();
        ParseCts?.Dispose();
        ParseCts = null;
        Queue.Clear();
        ClearOps();
        Rebuild();
        Invalidate();
        if (!string.IsNullOrEmpty(newSource))
        {
            StartParse(newSource);
        }
    }

    private void StartParse(string source)
    {
        ParseCts = new CancellationTokenSource();
        var token = ParseCts.Token;
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(source));
        _ = Task.Run(async () =>
        {
            try
            {
                await RunParseAsync(stream, token);
            }
            catch (OperationCanceledException)
            {
                return; // a newer Source superseded this parse
            }
            // Close the final line (it may lack its trailing newline). Enqueued after
            // every parse write, so the drain applies it last.
            Queue.FinishLine();
        }, token);
    }
}