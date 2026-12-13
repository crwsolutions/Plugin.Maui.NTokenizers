using System.ComponentModel;
using Plugin.Maui.NTokenizers.AiChat.App.ViewModels;

namespace Plugin.Maui.NTokenizers.AiChat.App;

/// <summary>
/// The streaming AI chat's page: presentation policy over the view model. State and
/// orchestration live in <see cref="ChatPageViewModel"/>; this page keeps only what
/// needs the visual tree — the bubbles' content-height clamps, the per-bubble wiring
/// of each templated MarkdownView's completion to its message, and the follow-the-stream
/// autoscroll.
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

        // Every bubble's MarkdownView: clamps each view to its content height (see
        // HeightBuffer) and — for the assistant bubbles — wires the view's completion
        // to its message. The user bubble's white text is the template's XAML
        // Foreground attribute, not code.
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

        if (FindBubbleItem(markdown) is ChatBubbleViewModel item && item.Kind != BubbleKind.User)
        {
            AttachStreamCompletion(markdown, item);
        }

        if (markdown.Parent is Grid host)
        {
            markdown.ContentHeightChanged += () =>
                host.HeightRequest = markdown.ContentHeight + HeightBuffer;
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
        // IsStreaming is only true while a parse runs, and SourceTask only carries
        // the captured markdown once one has. The view is attached before the
        // bubble's stream lands, so the report waits for the true→false pair: a
        // bare false (no parse started) must not complete the bubble with the
        // empty SourceTask.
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

    // Unconditional follow-the-stream.
    private void ScrollToBottom() =>
        _ = ChatScroll.ScrollToAsync(0, Math.Max(0, ChatStack.Height - ChatScroll.Height), animated: false);
}
