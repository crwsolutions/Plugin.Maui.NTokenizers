using System.ComponentModel;
using Plugin.Maui.NTokenizers.AiChat.App.ViewModels;

namespace Plugin.Maui.NTokenizers.AiChat.App;

/// <summary>
/// The streaming AI chat's page: presentation policy over the view model. State and
/// orchestration live in <see cref="ChatPageViewModel"/>; this page keeps only what
/// needs the visual tree — the welcome-to-chat input reparenting, the bubbles'
/// content-height clamps, the per-bubble wiring of each templated MarkdownView's
/// completion to its message, and the unconditional follow-the-stream autoscroll.
/// </summary>
public partial class ChatPage : ContentPage
{
    // The control keeps a 400 DIP minimum HeightRequest (a Win2D surface floor), so
    // each bubble's MarkdownView lives in a host whose fixed height clamps the view
    // to its actual content — otherwise every short bubble would be 400 px tall.
    // The buffer stands in for the renderer's internal top padding (8 pt).
    private const double HeightBuffer = 10;

    private readonly ChatPageViewModel _viewModel;

    // Every materialised bubble MarkdownView (the DescendantAdded hook collects
    // them), so a window resize can re-issue the bubble width without walking
    // the visual tree. Bubbles live as long as the page; so does this list.
    private readonly List<MarkdownView> _bubbleViews = [];

    public ChatPage(ChatPageViewModel viewModel)
    {
        _viewModel = viewModel;
        BindingContext = viewModel;
        InitializeComponent();

        // Enter sends on Windows (the platform handler in MauiProgram); Shift+Enter
        // inserts a newline. Other platforms send through the Send button. The
        // reparented bar keeps this subscription — it moves, it is not rebuilt.
        PromptEditor.SendRequested += (_, _) =>
        {
            if (_viewModel.SendCommand.CanExecute(null))
            {
                _viewModel.SendCommand.Execute(null);
            }
        };

        // Every bubble's MarkdownView: the control has no content-width measurement
        // (a GraphicsView measures 0 wide), so the page gives each one the demo's
        // fixed 80 % bubble width, clamps it to its content height (see HeightBuffer),
        // and — for the assistant bubbles — wires the view's completion to its message.
        ChatStack.DescendantAdded += OnDescendantAdded;

        // Window resize: every bubble keeps a fixed width (the control has no
        // content-width measurement), so a resize re-issues the width to each
        // materialised bubble's view — the control replays its layout at the new
        // width, and the content-height clamps follow through ContentHeightChanged.
        SizeChanged += (_, _) =>
        {
            foreach (var view in _bubbleViews)
            {
                view.WidthRequest = BubbleWidth;
            }
        };

        // DataTemplates have no binding context of their own, so the bubble's root
        // cannot bind IsVisible — the page wires the template selector instead.
        BindableLayout.SetItemTemplateSelector(
            BubbleStack,
            new BubbleTemplateSelector
            {
                UserTemplate = (DataTemplate)Resources["UserBubbleTemplate"],
                AssistantTemplate = (DataTemplate)Resources["AssistantBubbleTemplate"],
            });

        // Follow-the-stream, as the demo: every height change scrolls to the bottom
        // (the ShowCase's pin-release variant stays an option if this turns out
        // annoying in practice). The stack resizes with every bubble — a growing
        // answer, a landed turn, a failed turn alike.
        ChatStack.SizeChanged += (_, _) => ScrollToBottom();

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
    {
        base.OnNavigatedFrom(args);
        _viewModel.CancelRequest();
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
        _bubbleViews.Add(markdown);
        markdown.WidthRequest = BubbleWidth;

        // XAML's Style keyword routes to the View style system (IStyle), not to
        // MarkdownView's MarkdownStyle — so the user bubble's white text is set
        // here, before the text starts parsing (the parse's ops capture the style
        // at write time, so a late style change would not recolour anything).
        if (FindBubbleItem(markdown) is ChatBubbleViewModel item)
        {
            if (item.Kind == BubbleKind.User)
            {
                markdown.Style = new MarkdownStyle { Foreground = Colors.White };
                markdown.Text = item.Content;
            }
            else
            {
                AttachStreamCompletion(markdown, item);
            }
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

    // Wires one templated bubble's MarkdownView completion to its message: the
    // view model owns the message and the status, the page owns the visual tree —
    // the view model never references a view. When the parse ends (IsStreaming flips
    // back to false) the control's SourceTask has settled — completed with the
    // captured markdown, faulted with the stream's failure — so it is read then and
    // reported to the view model, which completes or fails the message.
    private void AttachStreamCompletion(MarkdownView markdown, ChatBubbleViewModel message)
    {
        var parsing = markdown.IsStreaming;

        void OnViewPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(MarkdownView.IsStreaming))
            {
                return;
            }
            if (markdown.IsStreaming)
            {
                parsing = true;
            }
            else if (parsing)
            {
                parsing = false;
                markdown.PropertyChanged -= OnViewPropertyChanged;
                _ = ReportParseAsync(markdown.SourceTask);
            }
        }

        markdown.PropertyChanged += OnViewPropertyChanged;

        async Task ReportParseAsync(Task<string> parse)
        {
            try
            {
                _viewModel.CompleteAnswer(message, await parse);
            }
            catch (Exception ex)
            {
                // A cancelled request is the user leaving, not an error to report.
                if (ex is not OperationCanceledException)
                {
                    _viewModel.FailAnswer(message, $"Error: {ex.Message}");
                }
            }
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ChatPageViewModel.IsChatStarted) && _viewModel.IsChatStarted)
        {
            // The first send: the input bar moves from the centred welcome
            // stack to the chat's bottom dock.
            InitialStack.Children.Remove(InputBar);
            InputDock.Children.Add(InputBar);
        }
    }

    // Unconditional follow-the-stream, as the demo.
    private void ScrollToBottom() =>
        _ = ChatScroll.ScrollToAsync(0, Math.Max(0, ChatStack.Height - ChatScroll.Height), animated: false);
}