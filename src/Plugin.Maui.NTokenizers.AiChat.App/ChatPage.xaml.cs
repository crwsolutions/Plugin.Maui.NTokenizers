using Plugin.Maui.NTokenizers.AiChat.App.ViewModels;

namespace Plugin.Maui.NTokenizers.AiChat.App;

/// <summary>
/// The streaming AI chat's page: presentation policy over the view model. State and
/// orchestration live in <see cref="ChatPageViewModel"/>; this page keeps only what
/// needs the visual tree — the welcome-to-chat input reparenting, the typing
/// indicator's pulse, the bubbles' content-height clamps, and the unconditional
/// follow-the-stream autoscroll.
/// </summary>
public partial class ChatPage : ContentPage
{
    // The control keeps a 400 DIP minimum HeightRequest (a Win2D surface floor), so
    // each bubble's MarkdownView lives in a host whose fixed height clamps the view
    // to its actual content — otherwise every short bubble would be 400 px tall.
    // The buffer stands in for the renderer's internal top padding (8 pt).
    private const double HeightBuffer = 10;

    private CancellationTokenSource? pulseCts;

    public ChatPage(ChatPageViewModel viewModel)
    {
        BindingContext = viewModel;
        InitializeComponent();

        // The view model needs the streaming control's SourceTask — hand it over.
        // The page is transient, so the reference dies with it.
        viewModel.StreamingView = StreamingMarkdown;

        // Enter sends on Windows (the platform handler in MauiProgram); Shift+Enter
        // inserts a newline. Other platforms send through the Send button. The
        // reparented bar keeps this subscription — it moves, it is not rebuilt.
        PromptEditor.SendRequested += (_, _) =>
        {
            if (viewModel.SendCommand.CanExecute(null))
            {
                viewModel.SendCommand.Execute(null);
            }
        };

        // Every bubble's MarkdownView: the control has no content-width measurement
        // (a GraphicsView measures 0 wide), so the page gives each one the demo's
        // fixed 80 % bubble width, and clamps it to its content height (see
        // HeightBuffer). The hook covers every generated (templated) bubble; the
        // dedicated streaming bubble is a static sibling that predates the hook,
        // so it is wired explicitly below.
        ChatStack.DescendantAdded += OnDescendantAdded;
        // The streaming bubble's width comes from the page's first measured size,
        // not from the constructor: the page has no width yet there, so BubbleWidth
        // would still be the pre-layout fallback and the streaming view would render
        // narrower than every completed (history) bubble. The subscription also
        // keeps it in step if the window is resized.
        SizeChanged += (_, _) => StreamingMarkdown.WidthRequest = BubbleWidth;
        StreamingMarkdown.ContentHeightChanged += () =>
            StreamingHost.HeightRequest = Math.Max(1, StreamingMarkdown.ContentHeight + HeightBuffer);

        // DataTemplates have no binding context of their own, so the bubble's root
        // cannot bind IsVisible — the page wires the template selector instead.
        // The selector belongs to the bubbles' dedicated container: BindableLayout
        // owns its layout's children exclusively, so the static typing/streaming
        // bubbles must not share it with the item collection.
        BindableLayout.SetItemTemplateSelector(
            BubbleStack,
            new BubbleTemplateSelector
            {
                UserTemplate = (DataTemplate)Resources["UserBubbleTemplate"],
                AssistantTemplate = (DataTemplate)Resources["AssistantBubbleTemplate"],
                ErrorTemplate = (DataTemplate)Resources["ErrorBubbleTemplate"],
            });

        // Follow-the-stream, as the demo: every height change scrolls to the bottom
        // (the ShowCase's pin-release variant stays an option if this turns out
        // annoying in practice). The stack hook covers a completed bubble landing;
        // the streaming hook covers the growing answer.
        ChatStack.SizeChanged += (_, _) => ScrollToBottom();
        StreamingMarkdown.ContentHeightChanged += ScrollToBottom;

        viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
    {
        base.OnNavigatedFrom(args);
        if (BindingContext is ChatPageViewModel vm)
        {
            vm.CancelRequest();
        }
        pulseCts?.Cancel();
    }

    // The demo's max-width 80 %: a fixed 80 % of the chat width (the control has
    // no content-width measurement). The page's width is used (not the scroll's) —
    // it is laid out from the first send, before the chat state has measured.
    private double BubbleWidth => Math.Max(200, (Width > 0 ? Width - 48 : 320) * 0.8);

    private void OnDescendantAdded(object? sender, ElementEventArgs e)
    {
        if (e.Element is not MarkdownView markdown)
        {
            return;
        }
        markdown.WidthRequest = BubbleWidth;

        // XAML's Style keyword routes to the View style system (IStyle), not to
        // MarkdownView's MarkdownStyle — so the user bubble's white text is set
        // here, before the text starts parsing (the parse's ops capture the style
        // at write time, so a late style change would not recolour anything).
        if (FindBubbleItem(markdown) is ChatBubbleViewModel { Kind: BubbleKind.User } item)
        {
            markdown.Style = new MarkdownStyle { Foreground = Colors.White };
            markdown.Text = item.Content;
        }

        if (markdown.Parent is Grid host)
        {
            markdown.ContentHeightChanged += () =>
                host.HeightRequest = Math.Max(1, markdown.ContentHeight + HeightBuffer);
        }
    }

    // Walks up to the templated bubble's root and returns its item.
    private static ChatBubbleViewModel? FindBubbleItem(Element element)
    {
        while (element is not null)
        {
            if (element.BindingContext is ChatBubbleViewModel vm)
            {
                return vm;
            }
            element = element.Parent;
        }
        return null;
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (BindingContext is not ChatPageViewModel vm)
        {
            return;
        }

        switch (e.PropertyName)
        {
            case nameof(ChatPageViewModel.IsChatStarted):
                // The first send: the input bar moves from the centred welcome
                // stack to the chat's bottom dock.
                if (vm.IsChatStarted)
                {
                    InitialStack.Children.Remove(InputBar);
                    InputDock.Children.Add(InputBar);
                }
                break;
            case nameof(ChatPageViewModel.IsStreaming):
            case nameof(ChatPageViewModel.StreamingSource):
                UpdateStreamingChrome(vm);
                ScrollToBottom();
                break;
        }
    }

    // The typing indicator shows while the view model streams and no source stream
    // has landed yet; the streaming bubble (bound to the stream) takes its place
    // the moment the model's first word lands. The pulse runs with the indicator.
    private void UpdateStreamingChrome(ChatPageViewModel vm)
    {
        TypingBubble.IsVisible = vm.IsStreaming && vm.StreamingSource is null;
        StreamingBubble.IsVisible = vm.StreamingSource is not null;

        if (TypingBubble.IsVisible)
        {
            pulseCts?.Cancel();
            pulseCts = new CancellationTokenSource();
            _ = PulseAsync(TypingLabel, pulseCts.Token);
        }
        else
        {
            pulseCts?.Cancel();
            pulseCts = null;
        }
    }

    // The demo's pulse: opacity oscillates 1 ↔ 0.2 on a 0.5 s half-cycle; the loop
    // stops once the indicator goes away.
    private static async Task PulseAsync(Label label, CancellationToken token)
    {
        try
        {
            while (label.Parent is not null && !token.IsCancellationRequested)
            {
                var target = label.Opacity > 0.5 ? 0.2 : 1.0;
                await label.FadeToAsync(target, 500, Easing.Linear);
            }
        }
        finally
        {
            label.Opacity = 1.0;
        }
    }

    // Unconditional follow-the-stream, as the demo.
    private void ScrollToBottom() =>
        _ = ChatScroll.ScrollToAsync(0, Math.Max(0, ChatStack.Height - ChatScroll.Height), animated: false);
}