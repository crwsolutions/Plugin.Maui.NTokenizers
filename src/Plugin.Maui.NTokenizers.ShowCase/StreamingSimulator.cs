using System.Text;
using System.Threading;

namespace Plugin.Maui.NTokenizers.ShowCase;

/// <summary>
/// Feeds the embedded <c>example_text.md</c> resource into a <see cref="ChunkedStream"/>
/// in small chunks (2-8 characters), simulating an AI token stream. When
/// <see cref="IsThrottled"/> is set, each chunk is preceded by a ~30 ms delay.
/// <see cref="Cancel"/> stops the pump and closes the stream mid-run; the
/// Markdown control sees EOF and keeps the partial document already rendered.
/// </summary>
public sealed class StreamingSimulator
{
    private Task? pumpTask;
    private readonly CancellationTokenSource pumpCts = new();

    public ChunkedStream Stream { get; }

    private volatile bool throttled = true;

    /// <summary>Whether the pump awaits a ~30 ms delay before each chunk (default true).</summary>
    public bool IsThrottled
    {
        get => throttled;
        set => throttled = value;
    }

    /// <summary>The full Markdown document as a string.</summary>
    public static string ExampleText { get; } = ReadExampleText();

    public StreamingSimulator()
    {
        Stream = new ChunkedStream();
    }

    /// <summary>Start the chunk pump (throttled mode only).</summary>
    public void StartPump()
    {
        if (pumpTask is not null)
        {
            return;
        }
        pumpTask = Task.Run(() => PumpAsync(Stream, pumpCts.Token));
    }

    /// <summary>
    /// Stops the pump and closes the stream; the control sees EOF at the point of
    /// cancellation and keeps the partial document already rendered.
    /// </summary>
    public void Cancel()
    {
        pumpCts.Cancel();
        Stream.Complete();
    }

    private static string ReadExampleText()
    {
        using Stream stream = typeof(StreamingSimulator).Assembly
            .GetManifestResourceStream("example_text.md")
            ?? throw new InvalidOperationException("Embedded resource 'example_text.md' not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private async Task PumpAsync(ChunkedStream target, CancellationToken token)
    {
        int i = 0;
        var rng = Random.Shared;
        int totalLength = ExampleText.Length;

        while (i < totalLength && !token.IsCancellationRequested)
        {
            if (throttled)
            {
                await Task.Delay(30, token);
            }

            int chunkSize = rng.Next(2, 9);
            int end = Math.Min(totalLength, i + chunkSize);
            int count = end - i;
            var buffer = new char[count];
            ExampleText.CopyTo(i, buffer, 0, count);
            target.Append(Encoding.UTF8.GetBytes(buffer));
            i = end;
        }

        // Normal completion and both cancellation paths close the stream so the
        // control sees EOF and keeps the (possibly partial) document it has.
        target.Complete();
    }
}
