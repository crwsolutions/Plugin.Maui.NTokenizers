using Plugin.Maui.NTokenizers.AiChat.App.ViewModels;

namespace Plugin.Maui.NTokenizers.AiChat.App;

/// <summary>
/// Picks the bubble template per item kind. A <see cref="DataTemplate"/>'s root
/// cannot bind (the template carries no binding context of its own), so the
/// user/assistant/error variants are separate templates this selector chooses.
/// </summary>
public sealed class BubbleTemplateSelector : DataTemplateSelector
{
    public DataTemplate? UserTemplate { get; set; }

    public DataTemplate? AssistantTemplate { get; set; }

    public DataTemplate? ErrorTemplate { get; set; }

    protected override DataTemplate OnSelectTemplate(object item, BindableObject bindableContainer) => item switch
    {
        ChatBubbleViewModel { Kind: BubbleKind.User } => UserTemplate
            ?? throw new InvalidOperationException("UserBubbleTemplate not found."),
        ChatBubbleViewModel { Kind: BubbleKind.Error } => ErrorTemplate
            ?? throw new InvalidOperationException("ErrorBubbleTemplate not found."),
        ChatBubbleViewModel => AssistantTemplate
            ?? throw new InvalidOperationException("AssistantBubbleTemplate not found."),
        _ => throw new NotSupportedException($"Unknown bubble item: {item}."),
    };
}