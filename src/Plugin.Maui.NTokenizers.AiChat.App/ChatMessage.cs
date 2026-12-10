namespace Plugin.Maui.NTokenizers.AiChat.App;

/// <summary>One chat turn entry. The content is the raw markdown the model produced —
/// never rendered output — so the model sees its own words next turn (the article's rule).</summary>
public record ChatMessage(string Role, string Content);

public record ChatRequestDto(List<ChatMessage> Messages);