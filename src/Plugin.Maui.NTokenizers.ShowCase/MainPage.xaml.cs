using Microsoft.Maui.Dispatching;

namespace Plugin.Maui.NTokenizers.ShowCase;

public partial class MainPage : ContentPage
{
    private StreamingSimulator? simulator;
    private IDispatcher dispatcher;

    public MainPage()
    {
        dispatcher = Dispatcher;
        InitializeComponent();
        StartStream();
    }

    private void StartStream()
    {
        simulator?.Dispose();

        Markdown.Stream = null;
        ContentScroll.ScrollToAsync(0, 0, false);

        simulator = new StreamingSimulator();
        SetStreaming(true);
        simulator.Completed += () => dispatcher.Dispatch(() => SetStreaming(false));
        Markdown.Stream = simulator.Stream;
    }

    private void SetStreaming(bool streaming)
    {
        StreamIndicator.IsRunning = streaming;
        StreamLabel.Text = streaming ? "Streaming…" : "Done";
        ScrollHint.Text = streaming ? "" : "Use the scrollbar to navigate";
    }

    private void OnRestartClicked(object? sender, EventArgs e) => StartStream();
}
