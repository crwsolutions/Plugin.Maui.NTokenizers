using Microsoft.Maui.Controls.Shapes;
using Plugin.Maui.NTokenizers;

namespace Plugin.Maui.NTokenizers.AiChat.App;

/// <summary>
/// The streaming AI chat, ported state-for-state from the browser demo
/// (NTokenizers.ShowCase.ToHtml.AiChat): welcome screen with a centred input box,
/// user/assistant bubbles, a pulsing typing indicator, and unconditional
/// follow-the-stream autoscroll. The bubbles are dynamic views with live streams
/// rather than bindable state, so the page is XAML + code-behind plus a ChatService.
/// </summary>
public partial class ChatPage : ContentPage
{
    // The demo's palette: the green of the header/bubble/button, the welcome heading.
    private static readonly Color BubbleGreen = Color.FromRgb(0x2E, 0x80, 0x3E);

    // The control keeps a 400 DIP minimum HeightRequest (a Win2D surface floor), so
    // each bubble's MarkdownView lives in a host whose fixed height clamps the view
    // to its actual content — otherwise every short bubble would be 400 px tall.
    // The buffer stands in for the renderer's internal top padding (8 pt).
    private const double HeightBuffer = 10;

    private readonly ChatService chatService;
    private readonly List<ChatMessage> history = [];
    private bool isStreaming;
    private bool chatStarted;
    private CancellationTokenSource? requestCts;

    public ChatPage(ChatService chatService)
    {
        this.chatService = chatService;
        InitializeComponent();

        // Enter sends on Windows (the platform handler in MauiProgram); Shift+Enter
        // inserts a newline. Other platforms send through the Send button.
        PromptEditor.SendRequested += (_, _) => _ = SendAsync();
    }

    protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
    {
        base.OnNavigatedFrom(args);
        requestCts?.Cancel();
    }

    private async void OnSendClicked(object? sender, EventArgs e) => await SendAsync();

    private async Task SendAsync()
    {
        var prompt = PromptEditor.Text?.Trim();
        if (string.IsNullOrEmpty(prompt) || isStreaming)
        {
            return;
        }

        isStreaming = true;
        SendButton.IsEnabled = false;
        PromptEditor.Text = string.Empty;
        history.Add(new ChatMessage("user", prompt));

        EnterChatState();
        AddUserBubble(prompt);

        var indicator = AddTypingIndicator();
        requestCts = new CancellationTokenSource();

        try
        {
            using var response = await chatService.PostAsync(history, requestCts.Token);

            // The response headers arrived: the streaming bubble takes the place of
            // the typing indicator. Assign the response stream itself — the control
            // reads it synchronously on its parse thread as bytes land, and the
            // stream's end is the parse's EOF: no pump, no ChunkedStream, no
            // Complete() to forget. The control captures the model's raw markdown as
            // it reads, so the client keeps no buffer of its own.
            RemoveTypingIndicator(indicator);
            var streaming = AddAssistantBubble();
            streaming.ContentHeightChanged += ScrollToBottom;
            streaming.Stream = await response.Content.ReadAsStreamAsync(requestCts.Token);
            var source = streaming.SourceTask;

            // Awaiting the source keeps the response (and its stream) alive until the
            // parse reaches EOF. The raw markdown the model produced goes back as the
            // history entry — never rendered output; the model must see its own words
            // next turn.
            history.Add(new ChatMessage("assistant", await source));
        }
        catch (Exception ex)
        {
            // Same error bubble as the browser demo.
            RemoveTypingIndicator(indicator);
            AddErrorBubble(ex.Message);
        }
        finally
        {
            requestCts?.Dispose();
            requestCts = null;
            isStreaming = false;
            SendButton.IsEnabled = true;
        }
    }

    // The first send switches the page from the welcome state to the chat state;
    // the very same input bar moves from the centred stack to the bottom dock.
    private void EnterChatState()
    {
        if (chatStarted)
        {
            return;
        }
        chatStarted = true;
        InitialState.IsVisible = false;
        ChatState.IsVisible = true;
        InitialStack.Children.Remove(InputBar);
        InputDock.Children.Add(InputBar);
    }

    private void AddUserBubble(string markdown)
    {
        var view = new MarkdownView
        {
            Background = Colors.Transparent,
            // White body text on the green bubble — the demo's `.message.user` colour.
            Style = new MarkdownStyle { Foreground = Colors.White },
            VerticalOptions = LayoutOptions.Start,
        };
        var bubble = CreateBubble(isUser: true);
        bubble.Content = CreateBubbledContent(view);
        ChatStack.Children.Add(bubble);
        view.ContentHeightChanged += ScrollToBottom;
        view.Text = markdown;
        ScrollToBottom();
    }

    private MarkdownView AddAssistantBubble()
    {
        var view = new MarkdownView
        {
            Background = Colors.Transparent,
            VerticalOptions = LayoutOptions.Start,
        };
        var bubble = CreateBubble(isUser: false);
        bubble.Content = CreateBubbledContent(view);
        ChatStack.Children.Add(bubble);
        ScrollToBottom();
        return view;
    }

    private Border AddTypingIndicator()
    {
        var label = new Label
        {
            Text = "…",
            FontSize = 24,
            TextColor = BubbleGreen,
        };
        var bubble = CreateBubble(isUser: false);
        bubble.Content = label;
        ChatStack.Children.Add(bubble);
        PulseAsync(label);
        ScrollToBottom();
        return bubble;
    }

    private void AddErrorBubble(string message)
    {
        var bubble = CreateBubble(isUser: false);
        bubble.Content = new Label
        {
            Text = $"Error: {message}",
            FontSize = 14,
            TextColor = Colors.Black,
        };
        ChatStack.Children.Add(bubble);
        ScrollToBottom();
    }

    // The typing indicator always lives in the chat stack.
    private void RemoveTypingIndicator(Border indicator) => ChatStack.Children.Remove(indicator);

    // The demo's pulse: opacity oscillates 1 ↔ 0.2 on a 0.5 s half-cycle; the loop
    // stops once the bubble leaves the tree.
    private static async void PulseAsync(Label label)
    {
        while (label.Parent is not null)
        {
            var target = label.Opacity > 0.5 ? 0.2 : 1.0;
            await label.FadeToAsync(target, 500, Easing.Linear);
        }
    }

    private Border CreateBubble(bool isUser)
    {
        var bubble = new Border
        {
            StrokeThickness = 0,
            // The user bubble gets extra breathing room at the bottom (the content
            // host clamps the MarkdownView, whose own bottom edge hugs the text).
            Padding = isUser ? new Thickness(16, 10, 16, 20) : new Thickness(16, 10),
            // The chat-bubble tail: three rounded corners, one square (Colin's choice,
            // 2026-12-08): the user's square corner is bottom-left, the assistant's
            // bottom-right — the corners point away from each sender.
            StrokeShape = new RoundRectangle
            {
                CornerRadius = isUser
                    ? new CornerRadius(20, 20, 20, 0)
                    : new CornerRadius(20, 20, 0, 20),
            },
            Background = isUser ? BubbleGreen : Colors.White,
            // The demo's max-width 80 %: the control has no content-width measurement, so
            // the bubble takes a fixed 80 % of the chat width (user right, assistant left).
            // The page's width is used (not the scroll's) — it is laid out from the first
            // send, before the chat state has measured.
            WidthRequest = Math.Max(200, (Width > 0 ? Width - 48 : 320) * 0.8),
            HorizontalOptions = isUser ? LayoutOptions.End : LayoutOptions.Start,
        };
        if (!isUser)
        {
            bubble.Shadow = new Shadow { Brush = Colors.Black, Offset = new Point(0, 1), Radius = 6, Opacity = 0.12f };
        }
        return bubble;
    }

    // Hosts the bubble's MarkdownView at its actual content height (see HeightBuffer).
    private Grid CreateBubbledContent(MarkdownView view)
    {
        var host = new Grid { HeightRequest = 1 };
        host.Children.Add(view);
        view.ContentHeightChanged += () => host.HeightRequest = Math.Max(1, view.ContentHeight + HeightBuffer);
        return host;
    }

    // Unconditional follow-the-stream, as the demo: every height change and every
    // added bubble scrolls to the bottom. (The ShowCase's pin-release variant stays
    // an option if this turns out annoying in practice.)
    private void ScrollToBottom() =>
        _ = ChatScroll.ScrollToAsync(0, Math.Max(0, ChatStack.Height - ChatScroll.Height), animated: false);
}