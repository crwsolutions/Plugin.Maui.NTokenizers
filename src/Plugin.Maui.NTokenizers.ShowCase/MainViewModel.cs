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

    [ObservableProperty]
    public partial string Font { get; set; } = "Fira Code";

    [ObservableProperty]
    public partial string MonospaceFont { get; set; } = "JetBrains Mono";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FontLabel))]
    public partial bool UseCustomFonts { get; set; } = true;

    public string FontLabel => UseCustomFonts
        ? "Fonts: Fira Code / JetBrains Mono"
        : "Fonts: system default";

    [RelayCommand]
    private void ToggleFonts()
    {
        UseCustomFonts = !UseCustomFonts;
        Font = UseCustomFonts ? "Fira Code" : string.Empty;
        MonospaceFont = UseCustomFonts ? "JetBrains Mono" : string.Empty;
    }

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
