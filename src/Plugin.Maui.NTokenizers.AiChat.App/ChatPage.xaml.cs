using System.Threading;
using CommunityToolkit.Maui.Core.Platform;
using Microsoft.Maui.Storage;
using Plugin.Maui.NTokenizers.AiChat.App.ViewModels;

namespace Plugin.Maui.NTokenizers.AiChat.App;

/// <summary>
/// The streaming AI chat's page: presentation policy over the view model. State and
/// orchestration live in <see cref="ChatPageViewModel"/>, the parse-completion
/// handling in the bubble itself (the assistant template binds the view's captured
/// source into it); this page keeps only what needs the visual tree — the
/// follow-the-stream autoscroll and the post-send keyboard dismissal.
/// </summary>
public partial class ChatPage : ContentPage
{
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
        // the prompt — Enter mid-stream would stack a second pending bubble. A
        // send that passes the gate also dismisses the soft keyboard.
        PromptEditor.SendRequested += (_, _) =>
        {
            if (_viewModel.SendCommand.CanExecute(null))
            {
                _viewModel.SendCommand.Execute(null);
                DismissKeyboard();
            }
        };

        // Follow-the-stream autoscroll: every height change scrolls to the bottom.
        // The stack resizes with every bubble — a growing answer, a landed turn, a
        // failed turn alike; the viewport resizes when the soft keyboard opens or
        // closes. Either resize re-pins the latest bubble into view. The views
        // size themselves to their content (the control's height is
        // content-driven), so nothing else is wired here.
        ChatStack.SizeChanged += (_, _) => ScrollToBottom();
        ChatScroll.SizeChanged += (_, _) => ScrollToBottom();
    }

    // Unconditional follow-the-stream.
    private void ScrollToBottom() =>
        _ = ChatScroll.ScrollToAsync(0, Math.Max(0, ChatStack.Height - ChatScroll.Height), animated: false);

    // The send button's Clicked fires AFTER its bound command has executed (MAUI's
    // ButtonElement runs the command first), and the command's synchronous part
    // has already closed the send gate — re-checking CanExecute here would always
    // read false. The gate is enforced upstream instead: a disabled button never
    // clicks, so a Clicked that fires means the send went through. Dismiss
    // unconditionally.
    private void OnSendClicked(object? sender, EventArgs e) => DismissKeyboard();

    // Copy a bubble's markdown to the clipboard. The icon is an Image (an
    // ImageButton is clamped to a 44x44 native minimum on WinUI, so its drawn size
    // never follows WidthRequest); the template's Image carries the bubble as its
    // binding context. Clipboard failures stay silent — the demo convention, the
    // same as the library's own code-block copy button.
    private void OnCopyTapped(object? sender, TappedEventArgs e)
    {
        if (sender is VisualElement { BindingContext: ChatBubbleViewModel bubble })
        {
            _ = Clipboard.SetTextAsync(bubble.Content);
        }
    }

    // Hide the soft keyboard after a send: the answer is read full-screen while
    // it streams, and tapping the input brings the keyboard back. The toolkit's
    // extension does the platform work (Android hides the IME through the window
    // of the focused view; iOS resigns the first responder).
    private void DismissKeyboard() =>
        _ = PromptEditor.HideKeyboardAsync(CancellationToken.None);
}
