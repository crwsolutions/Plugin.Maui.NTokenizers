using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Plugin.Maui.NTokenizers.AiChat.App.ViewModels;

/// <summary>
/// The chat's state and orchestration: the prompt, the completed bubbles, and the
/// one streaming slot. A send posts the history and returns as soon as the response
/// headers arrive; the response's content stream is then handed straight to the
/// bound <see cref="MarkdownView.Stream"/> — the control reads it as the model
/// streams and captures the raw markdown itself, so the client keeps no buffer of
/// its own. Awaiting the control's <see cref="MarkdownView.SourceTask"/> yields the
/// history entry: the model's own words, never rendered output.
/// </summary>
public partial class ChatPageViewModel : ObservableObject
{
    private readonly ChatService chatService;
    private readonly List<ChatMessage> history = [];
    private CancellationTokenSource? requestCts;

    public ChatPageViewModel(ChatService chatService)
    {
        this.chatService = chatService;
    }

    /// <summary>
    /// Set by the page: the live streaming <see cref="MarkdownView"/>. The page owns
    /// the view (one dedicated bubble at the bottom of the list), so it wires this —
    /// the view model needs the control's <see cref="MarkdownView.SourceTask"/>, not
    /// its pixels.
    /// </summary>
    public MarkdownView? StreamingView { get; set; }

    /// <summary>The prompt input's text (two-way bound).</summary>
    [ObservableProperty]
    public partial string PromptText { get; set; } = string.Empty;

    /// <summary>True while a send is in flight — drives the disabled send button
    /// and the typing indicator.</summary>
    [ObservableProperty]
    public partial bool IsStreaming { get; set; }

    /// <summary>True once the first message was sent: the page switches from the
    /// welcome state to the chat state.</summary>
    [ObservableProperty]
    public partial bool IsChatStarted { get; set; }

    /// <summary>The completed bubbles, oldest first. The assistant's streaming
    /// bubble becomes the last entry when its parse completes.</summary>
    public ObservableCollection<ChatBubbleViewModel> Bubbles { get; } = [];

    /// <summary>
    /// The stream the bound <see cref="MarkdownView"/> reads: the live HTTP response
    /// content stream while the model streams, <see langword="null"/> otherwise (the
    /// typing indicator shows in its place). Assigned once the response headers
    /// arrive; the control's parse end (EOF) marks the end of the stream.
    /// </summary>
    [ObservableProperty]
    public partial Stream? StreamingSource { get; set; }

    partial void OnPromptTextChanged(string value) => SendCommand.NotifyCanExecuteChanged();

    partial void OnIsStreamingChanged(bool value) => SendCommand.NotifyCanExecuteChanged();

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        var prompt = PromptText.Trim();
        if (prompt.Length == 0)
        {
            return;
        }

        IsStreaming = true;
        PromptText = string.Empty;
        history.Add(new ChatMessage("user", prompt));
        Bubbles.Add(ChatBubbleViewModel.User(prompt));
        IsChatStarted = true;
        requestCts = new CancellationTokenSource();

        try
        {
            using var response = await chatService.PostAsync(history, requestCts.Token);

            // The headers arrived: the streaming bubble takes the place of the
            // typing indicator. Assign the response stream itself — the control
            // reads it synchronously on its parse thread as bytes land, and the
            // stream's end is the parse's EOF.
            StreamingSource = await response.Content.ReadAsStreamAsync(requestCts.Token);
            var source = StreamingView?.SourceTask
                ?? throw new InvalidOperationException("The streaming MarkdownView is not attached.");

            // Awaiting the source keeps the response (and its stream) alive until
            // the parse reaches EOF. The raw markdown the model produced goes back
            // as the history entry — never rendered output; the model must see its
            // own words next turn.
            var answer = await source;
            history.Add(new ChatMessage("assistant", answer));

            // The answer lands in the history first: the page shows the completed
            // bubble before the streaming slot clears, so the content never blinks.
            Bubbles.Add(ChatBubbleViewModel.Assistant(answer));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A cancelled request is the user leaving, not an error to report.
            // The "Error: " prefix is the demo's.
            Bubbles.Add(ChatBubbleViewModel.Error($"Error: {ex.Message}"));
        }
        finally
        {
            StreamingSource = null;
            requestCts?.Dispose();
            requestCts = null;
            IsStreaming = false;
        }
    }

    private bool CanSend() => !IsStreaming && PromptText.Trim().Length > 0;

    /// <summary>Cancels the in-flight request (the page's leaving cue). The bound
    /// control drops the stream with it — the partial answer stays as it streamed.</summary>
    public void CancelRequest()
    {
        requestCts?.Cancel();
    }
}