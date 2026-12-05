using NTokenizers.Markdown;
using Plugin.Maui.NTokenizers.Internal.SharedCore.Blocks;

namespace Plugin.Maui.NTokenizers.Internal.SharedCore;

/// <summary>
/// One rendering context per markdown nesting level — a faithful port of the console
/// renderer's <c>MarkdownBlockContext</c>. A context owns the paragraph state and the
/// pending block separation, and — when the block recipe that created it declares a
/// left-side <see cref="FrameSpec"/> — the frame it pushes onto the shared writer when
/// it opens and pops on <see cref="Commit"/>. Heavy block families live in one file
/// each under <c>Blocks/</c> (the block-recipe architecture); this context stays
/// generic: it dispatches tokens through one-line delegations and never branches on a
/// block's identity beyond the dispatch table. Small blocks (text, paragraph, rule)
/// remain private cases here — the console's graduation rule.
///
/// Line-break policy (the console's): every block ends its content with
/// exactly one line break (<see cref="ISharedCoreWriter.FinishLine"/>), and a block that
/// follows a closed paragraph is preceded by exactly one blank line (the pending block
/// break). The '\n' Text tokens that separate blocks are block separation, not content:
/// they are consumed, never written. Where the tokenizer drops a block's final newline
/// (it does at a blockquote's true end), the uniform separation still holds — the blank
/// line comes from the pending break, deterministically.
///
/// Currently handled: paragraphs, blockquotes, lists and inline code; the other blocks
/// (heading, fenced code, table) are skipped in the default case until they join the core.
/// </summary>
internal sealed class SharedCoreContext
{
    private readonly ISharedCoreWriter writer;
    private readonly MarkdownStyle style;

    // The frame the block this context renders declares (null = the block owns no
    // frame). A context with a frame pushes it on open and, on Commit, finishes the
    // line and pops the frame — the frame-family commit (console: BlockKind Quote /
    // Code / Item). The frame declaration comes from the block recipe, so the core
    // only carries the spec, never block-specific branching.
    private readonly FrameSpec? frame;

    // True on the root context only: the document's own separator whitespace never
    // triggers the pending break (see WriteTokenAsync).
    private readonly bool isRoot;

    // True when the recipe declares that a following block may continue this context's
    // content (console: the list item's nested-list continuation): the pending block
    // separation then defers across the separation whitespace, so it resolves at the
    // next content token — as a continuation the recipe ends the line for, or as the
    // normal blank-line separation.
    private readonly bool continuations;

    // Per-level paragraph / separation state (console: _inParagraph / _pendingBlockBreak).
    private bool inParagraph;
    private bool pendingBlockBreak;

    /// <summary>
    /// Creates a context; a context with a declared frame pushes it on open
    /// (console: the MarkdownBlockContext constructor pushes the block's left-side frame).
    /// </summary>
    internal SharedCoreContext(ISharedCoreWriter writer, MarkdownStyle style, FrameSpec? frame = null, bool isRoot = false, bool continuations = false)
    {
        this.writer = writer;
        this.style = style;
        this.frame = frame;
        this.isRoot = isRoot;
        this.continuations = continuations;

        if (frame is not null)
        {
            writer.PushFrame(frame.Value);
        }
    }

    /// <summary>The typographic style, for block recipes that declare geometry from it.</summary>
    internal MarkdownStyle Style => style;

    /// <summary>
    /// Sets this context's pending block separation, so the next block written here (or,
    /// when this is a sub-document's context, the element that follows it in the parent)
    /// is preceded by exactly one blank line. Recipes call this where the tokenizer's
    /// separator newlines cannot be relied on (console model: deterministic separation).
    /// </summary>
    internal void RequestBlockSeparation() => pendingBlockBreak = true;

    /// <summary>
    /// Creates the child context of a sub-document block: same writer and style, the
    /// frame the recipe declares, never the root. <paramref name="continuations"/> declares
    /// that a following block may continue this child's content (the recipe owns that
    /// resolution — see <see cref="ContinueLine"/>).
    /// </summary>
    internal SharedCoreContext CreateChild(FrameSpec frame, bool continuations = false) => new(writer, style, frame, continuations: continuations);

    /// <summary>
    /// Resolves the pending block separation as a continuation: the separation is consumed
    /// and the current line is ended, without the blank-line separation — the block that
    /// follows continues this context's block (console: the item's nested-list continuation
    /// ends the item's line with EnsureNewLine instead of BlankLine). No-op when no
    /// separation is pending.
    /// </summary>
    internal void ContinueLine()
    {
        if (!pendingBlockBreak)
        {
            return;
        }

        pendingBlockBreak = false;
        writer.EnsureNewLine();
    }

    /// <summary>
    /// Dispatches a markdown token: block tokens route to dedicated handling (a block
    /// recipe registers a child context as its sub-document handler), inline/content
    /// tokens go straight to the writer. Runs on the parse thread.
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
            var rootSeparatorWhitespace = isRoot &&
                token.TokenType == MarkdownTokenType.Text &&
                !inParagraph &&
                string.IsNullOrWhiteSpace(token.Value);
            // A continuable context defers its pending separation across the separation
            // whitespace: the whitespace carries no content, and the separation must not
            // emit here — the next content token resolves it (console: deferToNestedList).
            var deferredContinuationWhitespace = continuations &&
                token.TokenType == MarkdownTokenType.Text &&
                string.IsNullOrWhiteSpace(token.Value);
            if (!rootSeparatorWhitespace && !deferredContinuationWhitespace)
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
                await QuoteBlock.WriteAsync(this, token);
                break;

            case MarkdownTokenType.UnorderedListItem:
                await ListBlock.WriteItemAsync(this, token, ordered: false);
                break;

            case MarkdownTokenType.OrderedListItem:
                await ListBlock.WriteItemAsync(this, token, ordered: true);
                break;

            case MarkdownTokenType.ListEnd:
                // The items already ended their lines on their commit; the completed list
                // only sets the separation that follows it. ListStart needs no case: its
                // console behavior is the continuation state the item recipe owns.
                ListBlock.WriteListEnd(this);
                break;

            default:
                // Later blocks of the core (heading, fenced code, table) join here.
                break;
        }
    }

    /// <summary>
    /// Commits the context when its container's inline content is complete (console:
    /// Commit): a frame-owning context ends the block's final line and pops its frame;
    /// any context drops its pending block separation (omitted at end of content).
    /// </summary>
    internal void Commit()
    {
        if (frame is not null)
        {
            writer.FinishLine();
            writer.PopFrame();
        }

        pendingBlockBreak = false;
    }
}
