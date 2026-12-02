using System.Text;
using System.Threading;

namespace Plugin.Maui.NTokenizers.ShowCase;

/// <summary>
/// Feeds the embedded <c>example_text.md</c> resource into a <see cref="ChunkedStream"/>
/// in small chunks (2-8 characters every ~30 ms), simulating an AI token stream.
/// </summary>
public sealed class StreamingSimulator : IDisposable
{
    private readonly Task pumpTask;

    public ChunkedStream Stream { get; }

    /// <summary>Raised on the thread pool when the simulated stream is fully emitted.</summary>
    public event Action? Completed;

    public StreamingSimulator()
    {
        Stream = new ChunkedStream();
        pumpTask = Task.Run(() => PumpAsync(Stream, CancellationToken.None))
            .ContinueWith(_ => Completed?.Invoke());
    }

    private static string ReadExampleText()
    {
        using Stream stream = typeof(StreamingSimulator).Assembly
            .GetManifestResourceStream("example_text.md")
            ?? throw new InvalidOperationException("Embedded resource 'example_text.md' not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static async Task PumpAsync(ChunkedStream target, CancellationToken token)
    {
        string text = ReadExampleText();
        int i = 0;
        var rng = Random.Shared;

        while (i < text.Length)
        {
            await Task.Delay(30, token);
            if (token.IsCancellationRequested)
            {
                return;
            }

            int chunkSize = rng.Next(2, 9);
            int end = Math.Min(text.Length, i + chunkSize);
            int count = end - i;
            var buffer = new char[count];
            text.CopyTo(i, buffer, 0, count);
            target.Append(Encoding.UTF8.GetBytes(buffer));
            i = end;
        }

        target.Complete();
    }

    public void Dispose()
    {
        Stream.Complete();
        try
        {
            pumpTask.Wait(TimeSpan.FromSeconds(2));
        }
        catch
        {
            // Best effort: the stream is already completed and the pump will stop at its next tick.
        }
    }
}
