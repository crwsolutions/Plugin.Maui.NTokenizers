using Microsoft.Maui.Dispatching;
using NTokenizers.Core;
using NTokenizers.Markdown;

namespace Plugin.Maui.NTokenizers.Internal;

/// <summary>
/// Streaming Markdown parse pipeline. Feeds a stream through
/// <c>BaseTokenizer{MarkdownToken}.ParseAsync</c>; the await in the token handler is
/// the producer/consumer boundary, so the tokenizer throttles itself to the client.
///
/// Container tokens (<see cref="MarkdownTokenType.Blockquote"/>) are recursed into via
/// <c>InlineMetadata{MarkdownToken}.ParseInlinesAsync</c> with the same handler. The
/// nesting depth for indentation is tracked on the handler's own stack.
///
/// Each batch of tokens between two main-thread dispatches is applied via the
/// <c>drainCallback</c>, giving word-by-word streaming rendering.
/// </summary>
internal sealed class TokenPipeline
{
    private readonly MarkdownDocumentModel model;
    private readonly IDispatcher dispatcher;
    private readonly Action drainCallback;
    private readonly Stack<int> quoteDepthStack = new();
    private bool notifyScheduled;
    private readonly object notifyGate = new();

    /// <param name="drainCallback">
    /// Called on the main thread whenever a batch of tokens is ready.
    /// Should drain the model, apply tokens, update scroll, and invalidate.
    /// </param>
    public TokenPipeline(MarkdownDocumentModel model, IDispatcher dispatcher, Action drainCallback)
    {
        this.model = model;
        this.dispatcher = dispatcher;
        this.drainCallback = drainCallback;
    }

    /// <summary>
    /// Runs a full parse of <paramref name="stream"/> on a background task and returns
    /// when the stream is exhausted (or cancelled).
    /// </summary>
    public Task RunAsync(Stream stream, CancellationToken token)
    {
        return Task.Run(() =>
        {
            var tokenizer = MarkdownTokenizer.Create();
            tokenizer.ParseAsync(stream, System.Text.Encoding.UTF8, token, HandleTokenAsync);
        }, token);
    }

    private async Task HandleTokenAsync(MarkdownToken token)
    {
        if (token.TokenType == MarkdownTokenType.Blockquote && token.Metadata is InlineMetadata<MarkdownToken> metadata)
        {
            quoteDepthStack.Push(quoteDepthStack.Count);
            try
            {
                // Await the inlines so the depth is correct for every inline token,
                // and so the tokenizer does not advance to the next block-level token
                // until this block is fully consumed.
                await metadata.ParseInlinesAsync(HandleTokenAsync, CancellationToken.None);
            }
            finally
            {
                quoteDepthStack.Pop();
            }
            ScheduleNotify();
            return;
        }

        model.AddToken(token, quoteDepthStack.Count > 0 ? quoteDepthStack.Peek() + 1 : 0);
        ScheduleNotify();
    }

    /// <summary>
    /// Schedules at most one main-thread drain+apply per batch. The parse thread sets
    /// <see cref="notifyScheduled"/> under a lock; the main-thread callback clears it
    /// before invoking the drain. This ensures each batch is applied exactly once.
    /// </summary>
    private void ScheduleNotify()
    {
        lock (notifyGate)
        {
            if (notifyScheduled)
            {
                return;
            }
            notifyScheduled = true;
        }
        dispatcher.Dispatch(() =>
        {
            lock (notifyGate)
            {
                notifyScheduled = false;
            }
            drainCallback();
        });
    }
}
