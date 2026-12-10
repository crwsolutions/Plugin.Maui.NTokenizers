using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.AiChat.App.ViewModels;

/// <summary>
/// One completed bubble in the chat history — a finished user prompt or assistant
/// answer. The streaming assistant bubble is not a view model: it is the dedicated
/// <see cref="ChatPageViewModel.StreamingSource"/> slot in the page (the live
/// <see cref="MarkdownView"/> bound to it), which becomes a <see cref="ChatBubbleViewModel"/>
/// when the parse completes.
/// </summary>
public partial class ChatBubbleViewModel : ObservableObject
{
    /// <summary>
    /// The bubble's shape, decided once at creation: a DataTemplate's root cannot be
    /// bound (the template has no binding context of its own), so the user/assistant
    /// and error variants are template-selector choices, not IsVisible branches.
    /// </summary>
    public BubbleKind Kind { get; init; }

    /// <summary>The raw markdown of the turn. User prompts render as markdown too —
    /// what the user typed is what the model saw.</summary>
    [ObservableProperty]
    public partial string Content { get; set; } = string.Empty;

    public static ChatBubbleViewModel User(string markdown) => new() { Kind = BubbleKind.User, Content = markdown };

    public static ChatBubbleViewModel Assistant(string markdown) => new() { Kind = BubbleKind.Assistant, Content = markdown };

    public static ChatBubbleViewModel Error(string message) => new() { Kind = BubbleKind.Error, Content = message };
}

public enum BubbleKind
{
    User,
    Assistant,
    Error,
}