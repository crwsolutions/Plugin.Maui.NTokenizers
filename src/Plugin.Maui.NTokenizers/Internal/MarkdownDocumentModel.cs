using NTokenizers.Markdown;

namespace Plugin.Maui.NTokenizers.Internal;

/// <summary>
/// Thread-safe document model: the parse thread appends tokens under a lock; the main
/// thread drains the pending list after each batch of coalesced notifications.
/// </summary>
internal sealed class MarkdownDocumentModel
{
    private readonly object gate = new();
    private readonly List<(MarkdownToken Token, int QuoteDepth)> pending = new();

    public void AddToken(MarkdownToken token, int quoteDepth)
    {
        lock (gate)
        {
            pending.Add((token, quoteDepth));
        }
    }

    /// <summary>Removes and returns all pending tokens in parse order.</summary>
    public List<(MarkdownToken Token, int QuoteDepth)> Drain()
    {
        lock (gate)
        {
            var result = new List<(MarkdownToken, int)>(pending.Count);
            result.AddRange(pending);
            pending.Clear();
            return result;
        }
    }

    /// <summary>Removes all pending tokens (used when a new stream supersedes this one).</summary>
    public void Clear()
    {
        lock (gate)
        {
            pending.Clear();
        }
    }
}
