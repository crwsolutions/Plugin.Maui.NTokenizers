using System.Collections.ObjectModel;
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
/// the raw markdown itself, so no buffer is kept in between. The page reports the
/// control's completion (<see cref="MarkdownView.SourceTask"/>) back through
/// <see cref="CompleteAnswer"/> — the view model never references a view.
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
        IsChatStarted = true;
        SendCommand.NotifyCanExecuteChanged();

        // The request token stays alive past the stream hand-over: cancelling it is
        // the page's leaving cue, and the pump still holds it mid-stream.
        _requestCts?.Dispose();
        _requestCts = new CancellationTokenSource();

        try
        {
            // The first word landed: the assistant bubble takes the pump stream —
            // its templated MarkdownView reads it on its parse thread as bytes
            // arrive, and the stream's end is the parse's EOF. The bubble's view
            // reports the completion back through CompleteAnswer/FailAnswer.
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
            FailAnswer(assistant, $"Error: {ex.Message}");
        }
    }

    private bool CanSend() =>
        PromptText.Trim().Length > 0
        && (Bubbles.Count == 0 || Bubbles[^1].Status is MessageStatus.Completed or MessageStatus.Failed);

    /// <summary>Reports the assistant bubble's completed parse: the markdown the
    /// control captured while streaming becomes the bubble's content — which is also
    /// the conversation's next-turn history (the send maps the completed bubbles to
    /// turns), never rendered output; the model must see its own words.</summary>
    public void CompleteAnswer(ChatBubbleViewModel assistant, string answer)
    {
        assistant.Complete(answer);
        SendCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Reports a failed parse (a faulted stream): the bubble shows the error.</summary>
    public void FailAnswer(ChatBubbleViewModel assistant, string error)
    {
        assistant.Fail(error);
        SendCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Cancels the in-flight request (the page's leaving cue). The bound
    /// control drops the stream with it — the partial answer stays as it streamed.</summary>
    public void CancelRequest()
    {
        _requestCts?.Cancel();
    }
}