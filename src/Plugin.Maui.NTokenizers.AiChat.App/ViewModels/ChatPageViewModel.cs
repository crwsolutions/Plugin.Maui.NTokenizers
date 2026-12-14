using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Plugin.Maui.NTokenizers.AiChat.App.ViewModels;

/// <summary>
/// The chat's state and orchestration: the prompt and the one message collection.
/// A streaming assistant reply is just another bubble: a send adds the user bubble
/// and a <see cref="MessageStatus.Pending"/> assistant bubble, and a send returns as
/// soon as the model's first word lands — the client's decoded stream then rides the
/// assistant bubble's <see cref="ChatBubbleViewModel.Stream"/> straight into its bound
/// <see cref="MarkdownView.Stream"/>, which reads it as the model streams and captures
/// the raw markdown itself, so no buffer is kept in between. The bubble consumes the
/// control's completion itself — the assistant template binds the view's captured
/// source into it; this view model never touches a view, it only watches the
/// assistant bubble's status for the send gate.
/// </summary>
public partial class ChatPageViewModel : ObservableObject
{
    private readonly ChatService _chatService;
    private CancellationTokenSource? _requestCts;

    public ChatPageViewModel(ChatService chatService)
    {
        _chatService = chatService;
    }

    /// <summary>The prompt input's text (two-way bound).</summary>
    [ObservableProperty]
    public partial string PromptText { get; set; } = string.Empty;

    /// <summary>True once the first message was sent: the page switches from the
    /// welcome state to the chat state.</summary>
    [ObservableProperty]
    public partial bool IsChatStarted { get; set; }

    /// <summary>The bubbles, oldest first — user and assistant alike. The send gate
    /// keys on the last message's <see cref="ChatBubbleViewModel.Status"/>.</summary>
    public ObservableCollection<ChatBubbleViewModel> Bubbles { get; } = [];

    partial void OnPromptTextChanged(string value) => SendCommand.NotifyCanExecuteChanged();

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        var prompt = PromptText.Trim();
        if (prompt.Length == 0)
        {
            return;
        }

        PromptText = string.Empty;
        Bubbles.Add(ChatBubbleViewModel.User(prompt));
        var assistant = ChatBubbleViewModel.Assistant();
        Bubbles.Add(assistant);
        assistant.PropertyChanged += OnAssistantPropertyChanged;
        IsChatStarted = true;
        SendCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();

        // The request token stays alive past the stream hand-over: cancelling it is
        // the page's leaving cue, and the pump still holds it mid-stream.
        _requestCts?.Dispose();
        _requestCts = new CancellationTokenSource();

        try
        {
            // The first word landed: the assistant bubble takes the pump stream —
            // its templated MarkdownView reads it on its parse thread as bytes
            // arrive, and the stream's end is the parse's EOF. The bubble consumes
            // the completion itself through its captured-source binding.
            var turns = Bubbles
                .Where(m => m.Status is MessageStatus.Completed)
                .Select(m => new ChatMessage(m.Kind == BubbleKind.User ? "user" : "assistant", m.Content))
                .ToList();
            assistant.Stream = await _chatService.StreamAsync(turns, _requestCts.Token);
            assistant.Status = MessageStatus.Streaming;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A cancelled request is the user leaving, not an error to report.
            // The "Error: " prefix is the demo's.
            assistant.Fail($"Error: {ex.Message}");
        }
    }

    private bool CanSend() =>
        PromptText.Trim().Length > 0
        && (Bubbles.Count == 0 || Bubbles[^1].Status is MessageStatus.Completed or MessageStatus.Failed);

    /// <summary>Clears the conversation (the header's bin button). Cancels the
    /// in-flight stream first — the pump drops with the request token, like the
    /// page's leaving cue — then empties the bubbles and resets to the welcome
    /// state. The shrinking stack scrolls the conversation back to the top by
    /// itself (the page's autoscroll keys on the stack's height).</summary>
    [RelayCommand(CanExecute = nameof(CanClear))]
    private void Clear()
    {
        _requestCts?.Cancel();
        Bubbles.Clear();
        PromptText = string.Empty;
        IsChatStarted = false;
        ClearCommand.NotifyCanExecuteChanged();
    }

    private bool CanClear() => Bubbles.Count > 0;

    // The send gate re-checks whenever the assistant bubble settles — by the bubble
    // itself (the parsed answer arrived) or by the pump's failure above.
    private void OnAssistantPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ChatBubbleViewModel.Status)
            && sender is ChatBubbleViewModel { Status: MessageStatus.Completed or MessageStatus.Failed })
        {
            SendCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>Cancels the in-flight request (the page's leaving cue). The bound
    /// control drops the stream with it — the partial answer stays as it streamed.</summary>
    public void CancelRequest()
    {
        _requestCts?.Cancel();
    }
}