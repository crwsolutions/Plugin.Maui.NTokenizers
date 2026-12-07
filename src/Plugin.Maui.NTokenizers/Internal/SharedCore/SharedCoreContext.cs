using NTokenizers.Markdown;
using NTokenizers.Markdown.Metadata;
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
/// Currently handled: paragraphs, blockquotes, lists, headings, custom containers, the
/// inline decorations, inline code, links, the image link-fallback, raw HTML tags,
/// footnotes, indented code, fenced code blocks and tables — every block family of the
/// core.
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

    // Heading state (active only on the heading's own child context — the recipe owns
    // when it is set; console: _headingActive). Plain Text inside a heading renders in
    // the heading style.
    private bool headingActive;

    // True when the recipe declared this context's content as preformatted code (console:
    // the code block context's kind styles its content as code): plain Text runs are
    // written monospace, and their leading spaces are content — the sink preserves them
    // (pre semantics).
    private bool preformatted;

    /// <summary>
    /// Declares this context's content as preformatted code, set by the recipe on the child
    /// context it just created (console: the code block context's BlockKind.Code): plain
    /// Text runs render in the monospace family and their leading spaces are preserved as
    /// content, like an HTML &lt;pre&gt;.
    /// </summary>
    internal void InitializePreformatted() => preformatted = true;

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

    /// <summary>The output contract this context writes to, for recipes that stamp decoration around the sub-document's text.</summary>
    internal ISharedCoreWriter Writer => writer;

    /// <summary>
    /// The heading's rendering state, set by the heading recipe on the child context it
    /// just created (console: InitializeHeading — private fields of the owning context):
    /// the style every run inside the heading takes (the recipe passes the bold weight).
    /// </summary>
    internal void InitializeHeading(FontStyleType fontStyle, int weight, Color color)
    {
        (headingActive, headingFontStyle, headingWeight, headingColor) = (true, fontStyle, weight, color);
    }

    // The heading state (console: _headingStyle).
    private FontStyleType headingFontStyle;
    private int headingWeight;
    private Color headingColor = Colors.Black;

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
        // The heading's sub-document streams inline decorations (bold, code, ...) too;
        // each run keeps its own font style — an *italic* run inside a heading stays
        // italic — but takes the heading's weight and color: every heading level
        // renders bold, and the heading's color covers the whole line.
        if (headingActive && token.TokenType is MarkdownTokenType.Bold or MarkdownTokenType.Italic or MarkdownTokenType.BoldItalic or MarkdownTokenType.CodeInline or MarkdownTokenType.HtmlTag)
        {
            if (!string.IsNullOrEmpty(token.Value))
            {
                var runStyle = style.GetStyle(token.TokenType).Style;
                writer.Write(token.Value, runStyle, headingWeight, headingColor, monospace: token.TokenType is MarkdownTokenType.CodeInline or MarkdownTokenType.HtmlTag);
            }
            return;
        }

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

                var (fontStyle, weight, color) = headingActive
                    ? (headingFontStyle, headingWeight, headingColor)
                    : style.GetStyle(MarkdownTokenType.Text);
                writer.Write(token.Value, fontStyle, weight, color, monospace: preformatted);
                break;

            case MarkdownTokenType.Italic:
            case MarkdownTokenType.Bold:
            case MarkdownTokenType.BoldItalic:
            // The remaining inline decorations (console: the default case writes the value
            // with the token's style): strikethrough, subscript/superscript, inserted and
            // marked text, and typographic replacement — whose value is already the
            // replacement character (©, ®, ™, §, ±), no markers. The paint
            // decoration (strike line, sub/sup shift, mark band) comes from the style table;
            // no MAUI canvas backend renders the attributed-text sub/sup attributes
            // (W2DCanvas.DrawText is unimplemented), so the renderer draws them itself.
            case MarkdownTokenType.Strikethrough:
            case MarkdownTokenType.Subscript:
            case MarkdownTokenType.Superscript:
            case MarkdownTokenType.InsertedText:
            case MarkdownTokenType.MarkedText:
            case MarkdownTokenType.TypographicReplacement:
                if (string.IsNullOrEmpty(token.Value))
                {
                    break;
                }

                var (inlineStyle, inlineWeight, inlineColor) = style.GetStyle(token.TokenType);
                writer.Write(token.Value, inlineStyle, inlineWeight, inlineColor, monospace: false, decoration: style.GetDecoration(token.TokenType));
                break;

            case MarkdownTokenType.Emoji:
                // The token value is the shortcode name without the ':' markers
                // (EmojiMetadata.Name). A name the registry knows resolves to its
                // emoji character (EmojiMetadata.TryGetUnicode — a popular-shortcode
                // table, like the ToHtml writer); unknown names fall back to the
                // :name: shortcode text (console: MarkdownEmojiWriter).
                if (string.IsNullOrEmpty(token.Value))
                {
                    break;
                }

                var emojiText = token.Metadata is EmojiMetadata emojiMeta && emojiMeta.TryGetUnicode(out var emoji)
                    ? emoji
                    : $":{token.Value}:";
                var (emojiStyle, emojiWeight, emojiColor) = style.GetStyle(MarkdownTokenType.Emoji);
                writer.Write(emojiText, emojiStyle, emojiWeight, emojiColor, monospace: false);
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

            case MarkdownTokenType.Link:
                // The token is self-contained: the metadata carries the URL and the display
                // text, and the label is not re-parsed (inline markup inside it stays literal).
                // An empty label ('[](url)') falls back to the URL itself — autolinks arrive
                // with Text pre-filled to the URL, so they never reach the fallback (console:
                // MarkdownLinkWriter). The run renders in the link style and carries the URL
                // (Href) for the view's click hit-test; the renderer paints the underline.
                if (token.Metadata is not LinkMetadata linkMeta || string.IsNullOrEmpty(linkMeta.Url))
                {
                    break;
                }

                var linkText = string.IsNullOrEmpty(linkMeta.Text) ? linkMeta.Url : linkMeta.Text;
                var (linkStyle, linkWeight, linkColor) = style.GetStyle(MarkdownTokenType.Link);
                writer.Write(linkText, linkStyle, linkWeight, linkColor, monospace: false, href: linkMeta.Url);
                break;

            case MarkdownTokenType.Image:
                // The image-as-link fallback (model decision — no pixel loading yet): the
                // token carries LinkMetadata like a link, but its value is the raw
                // '![…](…)' source and is never displayed. It renders as a clickable link —
                // a drawn picture-icon marker (the WriteIcon op: canvas geometry, no font
                // glyph, never underlined) plus the label — so an image reads as a door
                // to its URL: the label falls back alt → title → URL (the alt is null for
                // '![](url)' and empty for '![ ](url)', both covered by IsNullOrEmpty),
                // and the URL rides both segments for the existing click hit-test. An
                // empty URL skips silently, mirroring the Link guard.
                if (token.Metadata is not LinkMetadata imageMeta || string.IsNullOrEmpty(imageMeta.Url))
                {
                    break;
                }

                var imageLabel = !string.IsNullOrEmpty(imageMeta.Text)
                    ? imageMeta.Text
                    : !string.IsNullOrEmpty(imageMeta.Title)
                        ? imageMeta.Title
                        : imageMeta.Url;
                var (imageStyle, imageWeight, imageColor) = style.GetStyle(MarkdownTokenType.Link);
                writer.WriteIcon(InlineIconKind.Picture, imageColor, imageMeta.Url);
                writer.Write(imageLabel, imageStyle, imageWeight, imageColor, monospace: false, href: imageMeta.Url);
                break;

            case MarkdownTokenType.HtmlTag:
                // Inline raw HTML pass-through: the value is the tag span verbatim
                // (angle brackets included, one token per tag). It renders as a
                // monospace run in its own accent color — raw markup reads as
                // markup, not prose.
                if (string.IsNullOrEmpty(token.Value))
                {
                    break;
                }

                var (htmlStyle, htmlWeight, htmlColor) = style.GetStyle(MarkdownTokenType.HtmlTag);
                writer.Write(token.Value, htmlStyle, htmlWeight, htmlColor, monospace: true);
                break;

            case MarkdownTokenType.FootnoteReference:
                // The inline reference: the value (and the metadata id) is the identifier
                // without the '[^ ]' markers — the caret never reaches this renderer. It
                // renders as the bracketed id '[id]', as a superscript run: a reference is
                // a marker, not body text (model decision — the console's
                // MarkdownFootnoteWriter keeps the '[^id]' text and cannot shift; both the
                // caret-free notation and the superscript paint are this renderer's).
                if (token.Metadata is not FootnoteMetadata footnoteRefMeta)
                {
                    break;
                }

                var (fnRefStyle, fnRefWeight, fnRefColor) = style.GetStyle(MarkdownTokenType.FootnoteReference);
                writer.Write($"[{footnoteRefMeta.Id}]", fnRefStyle, fnRefWeight, fnRefColor, monospace: false, decoration: SharedCoreDecoration.Superscript);
                break;

            case MarkdownTokenType.FootnoteDefinition:
                // The definition arrives as one raw token: the value is the content as
                // written (multi-line, not re-parsed — inline markup inside stays literal).
                // It renders as a block: a short rule above (the GitHub-style footnote
                // separator, width capped by the style), then the '[id]:' marker (caret
                // stripped, like the reference) and the content in the footnote color. The
                // definition sets the separation that follows it — consecutive definitions
                // arrive without separator whitespace between them, so the tokenizer's
                // newlines cannot be relied on (deterministic separation, the console model).
                if (token.Metadata is not FootnoteMetadata footnoteMeta)
                {
                    break;
                }

                writer.HorizontalRule((float)style.FootnoteRuleWidth);
                var (fnStyle, fnWeight, fnColor) = style.GetStyle(MarkdownTokenType.FootnoteDefinition);
                writer.Write($"[{footnoteMeta.Id}]: {token.Value}", fnStyle, fnWeight, fnColor, monospace: false);
                writer.FinishLine();
                pendingBlockBreak = true;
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

            case MarkdownTokenType.Heading:
                await Blocks.HeadingBlock.WriteAsync(this, token);
                break;

            case MarkdownTokenType.CustomContainer:
                await CustomContainerBlock.WriteAsync(this, token);
                break;

            case MarkdownTokenType.IndentedCodeBlock:
                await IndentedCodeBlock.WriteAsync(this, token);
                break;

            case MarkdownTokenType.CodeBlock:
                await CodeBlock.WriteAsync(this, token);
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

            case MarkdownTokenType.Table:
                await TableBlock.WriteAsync(this, token);
                break;

            default:
                // Nothing left to dispatch: every block family of the core has a case
                // (or a recipe) above; unknown future tokens are skipped.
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
