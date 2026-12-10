using System.Text;
using System.Text.Json;

namespace Plugin.Maui.NTokenizers.AiChat.App;

/// <summary>
/// The backend client: POSTs the chat history to <c>/stream-chat</c> and returns the
/// response once its headers arrive. The caller assigns the response's content stream
/// straight to the MarkdownView — the control reads it as the model streams, and the
/// history entry comes from the control's captured source, not from this client.
/// </summary>
public sealed class ChatService
{
    // The AiChat.Api backend's port
    // (src/Plugin.Maui.NTokenizers.AiChat.Api/Properties/launchSettings.json).
    // Android emulator note: the host's localhost is 10.0.2.2 from inside the emulator.
    public const string BaseUrl = "http://localhost:5095";

    // A generated answer can run for minutes; the per-request CancellationTokenSource
    // governs the lifetime, not the client timeout.
    private readonly HttpClient http = new() { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>Sends the history and returns once the response headers arrived
    /// (the typing indicator's cue to hand over to the streaming bubble).</summary>
    public async Task<HttpResponseMessage> PostAsync(IReadOnlyList<ChatMessage> history, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/stream-chat")
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new ChatRequestDto(history.ToList())),
                Encoding.UTF8,
                "application/json"),
        };
        var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        return response;
    }
}
