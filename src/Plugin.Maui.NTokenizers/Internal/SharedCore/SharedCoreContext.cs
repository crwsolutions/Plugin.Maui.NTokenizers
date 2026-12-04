using NTokenizers.Markdown;
using NTokenizers.Markdown.Metadata;

namespace Plugin.Maui.NTokenizers.Internal.SharedCore;

/// <summary>
/// The kind of block a <see cref="SharedCoreContext"/> owns. It determines the left-side
/// frame the context pushes when it opens (and pops when it completes). Ported from the
/// console renderer's <c>BlockKind</c>; the quote is the first block, the other kinds
/// (code, list item) join additively.
/// </summary>
internal enum SharedCoreBlockKind
{
    /// <summary>No left-side frame (a root block or a flat paragraph).</summary>
    None,

    /// <summary>A blockquote: a bar on every line of its content (nested quotes nest frames).</summary>
    Quote,
}

/// <summary>
/// One rendering context per markdown nesting level — a faithful port of the console
/// renderer's <c>MarkdownBlockContext</c>. A context owns the paragraph state and the
/// pending block separation, and (per <see cref="SharedCoreBlockKind"/>) the left-side
/// frame it pushes onto the shared writer when it opens and pops on <see cref="Commit"/>.
/// The sub-document's tokens are dispatched to the child context, so the frame stack
/// always reflects the active nesting and a child never messages the parent.
///
/// Line-break policy (the console's): every block ends its content with
/// exactly one line break (<see cref="ISharedCoreWriter.FinishLine"/>), and a block that
/// follows a closed paragraph is preceded by exactly one blank line (the pending block
/// break). The '\n' Text tokens that separate blocks are block separation, not content:
/// they are consumed, never written. Where the tokenizer drops a block's final newline
/// (it does at a blockquote's true end), the uniform separation still holds — the blank
/// line comes from the pending break, deterministically.
///
/// Currently handled: paragraphs, blockquotes and inline code; the other blocks
/// (heading, list, fenced code, table) are skipped in the default case until they join
/// the core.
/// </summary>
internal sealed class SharedCoreContext
{
    private readonly ISharedCoreWriter writer;
    private readonly MarkdownStyle style;
    private readonly SharedCoreBlockKind kind;

    // Per-level paragraph / separation state (console: _inParagraph / _pendingBlockBreak).
    private bool inParagraph;
    private bool pendingBlockBreak;

    /// <summary>
    /// Creates a context; a quote context pushes its frame on open (console: the
    /// MarkdownBlockContext constructor pushes the block's left-side frame).
    /// </summary>
    internal SharedCoreContext(ISharedCoreWriter writer, MarkdownStyle style, SharedCoreBlockKind kind)
    {
        this.writer = writer;
        this.style = style;
        this.kind = kind;

        if (kind == SharedCoreBlockKind.Quote)
        {
            writer.PushQuoteFrame();
        }
    }

    /// <summary>
    /// Dispatches a markdown token: block tokens route to dedicated handling (a blockquote
    /// registers a child context as its sub-document handler), inline/content tokens go
    /// straight to the writer. Runs on the parse thread.
    /// </summary>
    internal async Task WriteTokenAsync(MarkdownToken token)
    {
        // Write the block separation that follows a closed paragraph, before the next
        // token. It is intentionally omitted when the paragraph is the last token: the
        // break is dropped by Commit at end of content. At the root the separator's own
        // whitespace tokens never trigger it (console root writer: the separation is
        // emitted before the next element, never by the separator itself) — without
        // this, the document's trailing newline would emit a blank line at the end.
        if (pendingBlockBreak)
        {
            var rootSeparatorWhitespace = kind == SharedCoreBlockKind.None &&
                token.TokenType == MarkdownTokenType.Text &&
                !inParagraph &&
                string.IsNullOrWhiteSpace(token.Value);
            if (!rootSeparatorWhitespace)
            {
                pendingBlockBreak = false;
                writer.BlankLine();
            }
        }

        switch (token.TokenType)
        {
            case MarkdownTokenType.ParagraphBlockStart:
                inParagraph = true;
                break;

            case MarkdownTokenType.ParagraphBlockEnd:
                if (inParagraph)
                {
                    inParagraph = false;
                    pendingBlockBreak = true;
                }
                break;

            case MarkdownTokenType.Text:
                // Newline/whitespace text outside a paragraph is block separation, not
                // content: it must never open an (empty) paragraph.
                if (!inParagraph)
                {
                    if (string.IsNullOrWhiteSpace(token.Value))
                    {
                        break;
                    }

                    // A block that streams inline-only content (no ParagraphBlockStart)
                    // opens a paragraph lazily so the content is tracked as paragraph content.
                    inParagraph = true;
                }

                var (fontStyle, weight, color) = style.GetStyle(MarkdownTokenType.Text);
                writer.Write(token.Value, fontStyle, weight, color, monospace: false);
                break;

            case MarkdownTokenType.Italic:
            case MarkdownTokenType.Bold:
            case MarkdownTokenType.BoldItalic:
            // The remaining inline decorations (console: the default case writes the value
            // with the token's style): strikethrough, subscript/superscript, inserted and
            // marked text. The token value is the content only — no markers. The paint
            // decoration (strike line, sub/sup shift, mark band) comes from the style table;
            // no MAUI canvas backend renders the attributed-text sub/sup attributes
            // (W2DCanvas.DrawText is unimplemented), so the renderer draws them itself.
            case MarkdownTokenType.Strikethrough:
            case MarkdownTokenType.Subscript:
            case MarkdownTokenType.Superscript:
            case MarkdownTokenType.InsertedText:
            case MarkdownTokenType.MarkedText:
                if (string.IsNullOrEmpty(token.Value))
                {
                    break;
                }

                var (inlineStyle, inlineWeight, inlineColor) = style.GetStyle(token.TokenType);
                writer.Write(token.Value, inlineStyle, inlineWeight, inlineColor, monospace: false, decoration: style.GetDecoration(token.TokenType));
                break;

            case MarkdownTokenType.CodeInline:
                // Inline code: the value is the code text itself (no backticks), inside a
                // paragraph. It carries the plain-text style plus the monospace family
                // (POC: no dedicated code style yet).
                if (string.IsNullOrEmpty(token.Value))
                {
                    break;
                }

                var (codeStyle, codeWeight, codeColor) = style.GetStyle(MarkdownTokenType.Text);
                writer.Write(token.Value, codeStyle, codeWeight, codeColor, monospace: true);
                break;

            case MarkdownTokenType.HorizontalRule:
                // The console ends any open line, writes the rule across the available
                // width, and ends it again; the separation before it comes from the
                // pending break like any other block (the tokenizer's separator newlines
                // are consumed above). No paragraph state is touched: a rule never opens
                // or closes one.
                writer.FinishLine();
                writer.HorizontalRule();
                writer.FinishLine();
                break;

            case MarkdownTokenType.Blockquote:
                await WriteBlockquoteAsync(token);
                break;

            default:
                // Later blocks of the core (heading, list, fenced code, table) join here.
                break;
        }
    }

    /// <summary>
    /// Commits the context when its container's inline content is complete (console:
    /// Commit): ends the block's final line and pops its left-side frame, and drops the
    /// pending block separation (omitted at end of content).
    /// </summary>
    internal void Commit()
    {
        if (kind == SharedCoreBlockKind.Quote)
        {
            writer.FinishLine();
            writer.PopQuoteFrame();
        }

        pendingBlockBreak = false;
    }

    // A blockquote is a sub-document: the quoted content streams through
    // ParseInlinesAsync. The child context (kind Quote) owns the bar frame; the parent
    // sets its own pending break so the element that follows the quote gets the uniform
    // blank-line separation even where the tokenizer drops the quote's final newlines.
    private async Task WriteBlockquoteAsync(MarkdownToken token)
    {
        if (token.Metadata is not BlockquoteMetadata metadata)
        {
            return;
        }

        pendingBlockBreak = true;

        var context = new SharedCoreContext(writer, style, SharedCoreBlockKind.Quote);
        await metadata.ParseInlinesAsync(context.WriteTokenAsync);
        context.Commit();
    }
}
