using System.Text;
using System.Text.Json;

namespace Plugin.Maui.NTokenizers.Maui.App;

/// <summary>
/// The backend client: POSTs the chat history to <c>/stream-chat</c> and pumps the
/// raw markdown chunks into the assistant bubble's <see cref="ChunkedStream"/> while
/// accumulating the decoded text for the history entry.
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

    /// <summary>Pumps the response body until EOF: every decoded chunk goes to the
    /// <see cref="ChunkedStream"/> the MarkdownView parses and into the accumulator
    /// that becomes the assistant's history entry.</summary>
    public async Task PumpAsync(HttpResponseMessage response, ChunkedStream stream, StringBuilder accumulated, CancellationToken cancellationToken)
    {
        await using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(responseStream, Encoding.UTF8);

        var buffer = new char[4096];
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)) > 0)
        {
            var text = new string(buffer, 0, read);
            // The decoded string is the source of truth: the StreamReader holds a
            // partial multibyte sequence until the rest arrives, so an emoji or ë
            // split across two TCP reads stays intact — and the history entry must
            // be the raw markdown the model produced, never rendered output.
            accumulated.Append(text);
            stream.Append(Encoding.UTF8.GetBytes(text));
        }
    }
}
