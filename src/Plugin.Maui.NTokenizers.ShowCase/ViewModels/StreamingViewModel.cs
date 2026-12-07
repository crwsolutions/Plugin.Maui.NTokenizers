using CommunityToolkit.Mvvm.ComponentModel;
using System.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

public partial class StreamingViewModel : ObservableObject, IDisposable
{
    private StreamingSimulator? _simulator;
    private readonly string? _sampleText;

    public StreamingViewModel()
    {
    }

    /// <param name="sampleText">The document the pump streams; <c>null</c> streams
    /// <see cref="StreamingSimulator.ExampleText"/>.</param>
    protected StreamingViewModel(string? sampleText)
    {
        _sampleText = sampleText;
    }

    /// <summary>
    /// The chunked stream fed by the <see cref="StreamingSimulator"/> (a fresh throttled
    /// pump on every navigation to the page).
    /// </summary>
    [ObservableProperty]
    public partial Stream? ContentStream { get; set; }

    /// <summary>
    /// Starts a fresh streaming run: cancels any running pump and replaces the bound stream
    /// with a new throttled one (~30 ms per chunk).
    /// </summary>
    public Task LoadAsync()
    {
        _simulator?.Cancel();
        _simulator = null;
        ContentStream = null;

        var sim = new StreamingSimulator(_sampleText);
        sim.StartPump();
        _simulator = sim;
        ContentStream = sim.Stream;

        return Task.CompletedTask;
    }

    /// <summary>Stops the running pump without replacing the stream.</summary>
    public void StopStreaming()
    {
        _simulator?.Cancel();
        _simulator = null;
    }

    public void Dispose()
    {
        _simulator?.Cancel();
        _simulator = null;
    }
}
