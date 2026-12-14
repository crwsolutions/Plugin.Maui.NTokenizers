using Plugin.Maui.NTokenizers.AiChat.App.ViewModels;

namespace Plugin.Maui.NTokenizers.AiChat.App;

/// <summary>
/// The streaming AI chat's page: presentation policy over the view model. State and
/// orchestration live in <see cref="ChatPageViewModel"/>, the parse-completion
/// handling in the bubble itself (the assistant template binds the view's captured
/// source into it); this page keeps only what needs the visual tree — the bubbles'
/// content-height clamps and the follow-the-stream autoscroll.
/// </summary>
public partial class ChatPage : ContentPage
{
    // The control keeps a 400 DIP minimum HeightRequest (a Win2D surface floor), so
    // each bubble's MarkdownView lives in a host whose fixed height clamps the view
    // to its actual content — otherwise every short bubble would be 400 px tall.
    // The buffer stands in for the renderer's internal top padding (8 pt).
    private const double HeightBuffer = 10;

    private readonly ChatPageViewModel _viewModel;

    public ChatPage(ChatPageViewModel viewModel)
    {
        _viewModel = viewModel;
        BindingContext = viewModel;
        InitializeComponent();

        // Enter sends on Windows (the platform handler in MauiProgram); Shift+Enter
        // inserts a newline. Other platforms send through the Send button. The
        // CanExecute check is the send gate (the last turn must be settled):
        // RelayCommand.Execute does not consult it, and SendAsync re-checks only
        // the prompt — Enter mid-stream would stack a second pending bubble.
        PromptEditor.SendRequested += (_, _) =>
        {
            if (_viewModel.SendCommand.CanExecute(null))
            {
                _viewModel.SendCommand.Execute(null);
            }
        };

        // Every bubble's MarkdownView: clamps the view to its content height (see
        // HeightBuffer). The parse completion never touches the page — the
        // assistant template binds the view's captured source into the bubble.
        // The user bubble's white text is the template's XAML Foreground attribute,
        // not code.
        ChatStack.DescendantAdded += OnDescendantAdded;

        // Follow-the-stream autoscroll: every height change scrolls to the bottom.
        // The stack resizes with every bubble — a growing answer, a landed turn, a
        // failed turn alike.
        ChatStack.SizeChanged += (_, _) => ScrollToBottom();
    }

    private void OnDescendantAdded(object? sender, ElementEventArgs e)
    {
        if (e.Element is not MarkdownView markdown)
        {
            return;
        }

        if (markdown.Parent is Grid host)
        {
            markdown.ContentHeightChanged += () =>
                host.HeightRequest = markdown.ContentHeight + HeightBuffer;
        }
    }

    // Unconditional follow-the-stream.
    private void ScrollToBottom() =>
        _ = ChatScroll.ScrollToAsync(0, Math.Max(0, ChatStack.Height - ChatScroll.Height), animated: false);
}
