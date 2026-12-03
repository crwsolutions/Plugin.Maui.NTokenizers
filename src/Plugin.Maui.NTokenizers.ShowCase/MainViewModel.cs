using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Plugin.Maui.NTokenizers.ShowCase;

public sealed partial class MainViewModel : ObservableObject
{
    private StreamingSimulator? _simulator;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DelayLabel))]
    public partial bool Throttled { get; set; }

    public string? DelayLabel => Throttled ? "Delay 30ms" : "Instant";

    [ObservableProperty]
    public partial string? MarkdownText { get; set; }

    [ObservableProperty]
    public partial Stream? ContentStream { get; set; }

    [RelayCommand]
    private void Restart()
    {
        _simulator?.Cancel();
        _simulator = null;

        MarkdownText = null;
        ContentStream = null;

        if (Throttled)
        {
            // Throttled: stream chunk-by-chunk through the Stream binding.
            var sim = new StreamingSimulator();
            sim.StartPump();
            _simulator = sim;
            ContentStream = sim.Stream;
        }
        else
        {
            // Instant: feed the full text directly — no simulator needed.
            MarkdownText = StreamingSimulator.ExampleText;
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        _simulator?.Cancel();
    }
}
