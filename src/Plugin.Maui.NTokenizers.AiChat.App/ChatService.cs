using System.Diagnostics;
using System.IO.Pipelines;
using System.Text;
using Microsoft.Extensions.AI;
using AiChatMessage = Microsoft.Extensions.AI.ChatMessage;

namespace Plugin.Maui.NTokenizers.AiChat.App;

/// <summary>
/// The LLM client: streams the chat history through an OpenAI-protocol chat client
/// (Microsoft.Extensions.AI over the OpenAI SDK) and returns the answer's raw
/// markdown as a stream — each streamed update's text is written into it as the
/// model produces it. The caller assigns that stream to the MarkdownView — the
/// control reads it as the model streams, and the history entry comes from the
/// control's captured source, not from this client. The chat client is built and
/// registered at the DI registration in MauiProgram (endpoint, model and key live
/// there).
/// </summary>
public sealed class ChatService
{
    private readonly IChatClient _chatClient;

    public ChatService(IChatClient chatClient)
    {
        _chatClient = chatClient;
    }

    /// <summary>Starts the turn and returns the answer's stream once the model's
    /// first chunk landed (the typing indicator's cue to hand over to the streaming
    /// bubble). A background pump writes the streamed updates into the pipe; the
    /// stream's end is the pipe's EOF, its failure a faulted read.</summary>
    public async Task<Stream> StreamAsync(IReadOnlyList<ChatMessage> history, CancellationToken cancellationToken)
    {
        var pipe = new Pipe();
        var firstChunk = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var messages = history
            .Select(m => new AiChatMessage(
                m.Role == "user" ? ChatRole.User : ChatRole.Assistant,
                m.Content))
            .ToList();

        // Task.Run without the token: an already-cancelled request must still run
        // the pump — its enumeration fails at once, the pipe completes with the
        // exception and the waiter below is released. (Handing the token to
        // Task.Run would skip the delegate and complete nothing.)
        _ = Task.Run(() => PumpAsync(messages, pipe, firstChunk, cancellationToken), CancellationToken.None);

        // The typing indicator stays until the model's first chunk: a dead server
        // or a cancelled request faults the pump and releases the wait, so the
        // error surfaces through the parse either way.
        await firstChunk.Task;
        return pipe.Reader.AsStream();
    }

    // Pumps the streamed updates into the pipe; the first non-empty piece releases
    // the waiter (the console reference's firstChunkTask). A failure (dead server,
    // cancelled request) completes the pipe with the exception so the parse
    // rethrows it and the chat shows the error bubble — a plain complete would
    // read as a finished answer.
    private async Task PumpAsync(
        List<AiChatMessage> messages,
        Pipe pipe,
        TaskCompletionSource firstChunk,
        CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var chunk in _chatClient.GetStreamingResponseAsync(messages, null, cancellationToken))
            {
                if (!string.IsNullOrEmpty(chunk.Text))
                {
                    Debug.Write(chunk.Text);
                    firstChunk.TrySetResult();
                    await pipe.Writer.WriteAsync(Encoding.UTF8.GetBytes(chunk.Text), cancellationToken);
                }
            }
        }
        catch (Exception ex)
        {
            firstChunk.TrySetResult();
            await pipe.Writer.CompleteAsync(ex);
            return;
        }

        firstChunk.TrySetResult();
        await pipe.Writer.CompleteAsync();
    }
}
