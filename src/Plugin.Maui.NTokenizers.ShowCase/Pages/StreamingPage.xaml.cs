using Plugin.Maui.NTokenizers.ShowCase.ViewModels;

namespace Plugin.Maui.NTokenizers.ShowCase.Pages;

public partial class StreamingPage : ContentPage
{
    // Sticky bottom: while the reader sits at the end, follow the stream down; the
    // moment they scroll up to re-read, the pin releases and new chunks stop
    // yanking them. Policy lives here in the page — the control only reports
    // facts (ContentHeightChanged / ContentHeight).
    private const double PinTolerance = 40; // DIPs of slack counted as "still at the end"
    private bool _pinnedToBottom = true;

    public StreamingPage(StreamingViewModel viewModel)
    {
        BindingContext = viewModel;
        InitializeComponent();

        Markdown.ContentHeightChanged += OnContentHeightChanged;
        Scroll.Scrolled += OnScrolled;
    }

    protected override async void OnNavigatedTo(NavigatedToEventArgs args)
    {
        base.OnNavigatedTo(args);

        if (BindingContext is StreamingViewModel vm)
        {
            await vm.LoadAsync();
        }
    }

    protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
    {
        base.OnNavigatedFrom(args);

        if (BindingContext is StreamingViewModel vm)
        {
            vm.StopStreaming();
        }
    }

    // Any scroll (user or programmatic) re-evaluates the pin: near the bottom keeps
    // it, scrolling up releases it.
    private void OnScrolled(object? sender, ScrolledEventArgs e)
    {
        _pinnedToBottom = Scroll.ScrollY >= BottomOffset() - PinTolerance;
    }

    private void OnContentHeightChanged()
    {
        if (_pinnedToBottom)
        {
            _ = Scroll.ScrollToAsync(0, BottomOffset(), animated: false);
        }
    }

    // The scroll offset that puts the last content line in view (0 while the
    // content is shorter than the viewport).
    private double BottomOffset() => Math.Max(0, Markdown.Height - Scroll.Height);
}