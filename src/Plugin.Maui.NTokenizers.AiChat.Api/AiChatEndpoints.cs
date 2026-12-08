using Microsoft.Extensions.AI;
using System.Text.Json;

/// <summary>
/// The streaming chat endpoint: POST /stream-chat answers with the raw markdown
/// chunks of the LLM response, flushed per chunk. No converter in between — the
/// MAUI client renders the token stream locally with the MarkdownView control.
/// </summary>
public static class AiChatEndpoints
{
    public static IEndpointRouteBuilder MapAiChatEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/stream-chat", async (HttpContext context, IChatClient chatClient) =>
        {
            var request = await JsonSerializer.DeserializeAsync<ChatRequestDto>(context.Request.Body)
                ?? throw new ArgumentException("Invalid request");

            context.Response.ContentType = "text/markdown; charset=utf-8";

            // A failure here (e.g. the LLM server is down) propagates out of the
            // endpoint before the response starts and is logged by Kestrel.
            await foreach (var chunk in chatClient.GetStreamingResponseAsync(ToChatMessages(request.Messages), null))
            {
                if (!string.IsNullOrEmpty(chunk.Text))
                {
                    await context.Response.WriteAsync(chunk.Text);
                    // The flush is the whole streaming mechanism: no TextWriter in
                    // between buffers, so one write + flush per chunk reaches the
                    // client as soon as the model produced it.
                    await context.Response.Body.FlushAsync();
                }
            }
        });

        return endpoints;
    }

    private static List<ChatMessage> ToChatMessages(List<ChatMessageDto> messages) =>
        messages.Select(m => new ChatMessage(
            m.Role == "user" ? ChatRole.User : ChatRole.Assistant,
            m.Content)).ToList();
}