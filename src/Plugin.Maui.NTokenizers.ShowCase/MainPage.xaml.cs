using Microsoft.Maui.Dispatching;

namespace Plugin.Maui.NTokenizers.ShowCase;

public partial class MainPage : ContentPage
{
    private StreamingSimulator? pocSimulator;
    private StreamingSimulator? coreSimulator;
    private IDispatcher dispatcher;

    // Guards the completion counter against a stale simulator's Completed event
    // firing after a restart.
    private int generation;
    private int pendingCompletions;

    public MainPage()
    {
        dispatcher = Dispatcher;
        InitializeComponent();
        StartStream();
    }

    private void StartStream()
    {
        pocSimulator?.Dispose();
        coreSimulator?.Dispose();
        pocSimulator = null;
        coreSimulator = null;

        PocView.Stream = null;
        CoreView.Stream = null;
        PocScroll.ScrollToAsync(0, 0, false);
        CoreScroll.ScrollToAsync(0, 0, false);

        int gen = Interlocked.Increment(ref generation);
        Interlocked.Exchange(ref pendingCompletions, 2);

        // Both views stream the same embedded document, each through its own
        // backend: the POC's flat \n-driven engine, and the SharedCore
        // block/frame experiment.
        pocSimulator = new StreamingSimulator();
        coreSimulator = new StreamingSimulator();
        pocSimulator.Completed += () => OnSimulatorCompleted(gen);
        coreSimulator.Completed += () => OnSimulatorCompleted(gen);

        SetStreaming(true);
        PocView.Stream = pocSimulator.Stream;
        CoreView.Stream = coreSimulator.Stream;
    }

    private void OnSimulatorCompleted(int gen)
    {
        if (gen != generation)
        {
            return;
        }

        if (Interlocked.Decrement(ref pendingCompletions) == 0)
        {
            dispatcher.Dispatch(() => SetStreaming(false));
        }
    }

    private void SetStreaming(bool streaming)
    {
        StreamIndicator.IsRunning = streaming;
        StreamLabel.Text = streaming ? "Streaming…" : "Done";
        ScrollHint.Text = streaming ? "" : "Use the scrollbars to navigate";
    }

    private void OnRestartClicked(object? sender, EventArgs e) => StartStream();
}
