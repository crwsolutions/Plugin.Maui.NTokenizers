using System.Text;
using System.Threading;

namespace Plugin.Maui.NTokenizers.ShowCase;

/// <summary>
/// Feeds a sample document into a <see cref="ChunkedStream"/> in small chunks
/// (2-8 characters), simulating an AI token stream. By default the embedded
/// <c>example_text.md</c> resource; pass text to the constructor to pump another
/// document (the C# pages pump <see cref="CSharpSample.Source"/>). Each chunk is preceded by a
/// ~30 ms delay, simulating the throttled arrival of AI tokens. <see cref="Cancel"/>
/// stops the pump and closes the stream mid-run; the Markdown control sees EOF and
/// keeps the partial document already rendered.
/// </summary>
public sealed class StreamingSimulator
{
    private Task? _pumpTask;
    private readonly CancellationTokenSource _pumpCts = new();
    private readonly string _text;

    public ChunkedStream Stream { get; }

    /// <summary>The full example Markdown document as a string.</summary>
    public static string ExampleText { get; } = ReadResource("example_text.md");

    public StreamingSimulator() : this(ExampleText)
    {
    }

    /// <param name="text">The document to pump; <c>null</c> falls back to <see cref="ExampleText"/>.</param>
    public StreamingSimulator(string? text)
    {
        _text = text ?? ExampleText;
        Stream = new ChunkedStream();
    }

    /// <summary>Start the chunk pump.</summary>
    public void StartPump()
    {
        if (_pumpTask is not null)
        {
            return;
        }
        _pumpTask = Task.Run(() => PumpAsync(Stream, _pumpCts.Token));
    }

    /// <summary>
    /// Stops the pump and closes the stream; the control sees EOF at the point of
    /// cancellation and keeps the partial document already rendered.
    /// </summary>
    public void Cancel()
    {
        _pumpCts.Cancel();
        Stream.Complete();
    }

    private static string ReadResource(string name)
    {
        using Stream stream = typeof(StreamingSimulator).Assembly
            .GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Embedded resource '{name}' not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private async Task PumpAsync(ChunkedStream target, CancellationToken token)
    {
        int i = 0;
        var rng = Random.Shared;
        int totalLength = _text.Length;

        while (i < totalLength && !token.IsCancellationRequested)
        {
            await Task.Delay(30, token);

            int chunkSize = rng.Next(2, 9);
            int end = Math.Min(totalLength, i + chunkSize);
            int count = end - i;
            var buffer = new char[count];
            _text.CopyTo(i, buffer, 0, count);
            target.Append(Encoding.UTF8.GetBytes(buffer));
            i = end;
        }

        // Normal completion and both cancellation paths close the stream so the
        // control sees EOF and keeps the (possibly partial) document it has.
        target.Complete();
    }
}
