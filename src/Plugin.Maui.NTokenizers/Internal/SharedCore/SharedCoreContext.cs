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
/// break). Since the tokenizer's block-separator whitespace contract (NTokenizers
/// 10.0.0-local.6), every input line ending reaches the stream exactly once as a
/// whitespace-only Text token — but a box renderer does not write separators: it ignores
/// them everywhere (the contract's single consumer rule) and synthesizes the uniform
/// separation itself, so the blank line comes from the pending break, deterministically,
/// whatever the stream carried.
///
/// Currently handled: paragraphs, blockquotes, lists, headings, custom containers, the
/// inline decorations, inline code, links, the image link-fallback, raw HTML tags,
/// footnotes, indented code, fenced code blocks and tables — every block family of the
/// core.
/// </summary>
internal sealed class SharedCoreContext
{
    private readonly ISharedCoreWriter _writer;
    private readonly MarkdownStyle _style;

    // The frame the block this context renders declares (null = the block owns no
    // frame). A context with a frame pushes it on open and, on Commit, finishes the
    // line and pops the frame — the frame-family commit (console: BlockKind Quote /
    // Code / Item). The frame declaration comes from the block recipe, so the core
    // only carries the spec, never block-specific branching.
    private readonly FrameSpec? _frame;

    // The color every run this context writes inherits (set by the recipe on the child
    // context it just created; inherited by the children it creates in turn): a block
    // whose content is painted in one color throughout — its sub-document cascades, the
    // way a container's CSS color cascades in HTML. Null: the per-token styles decide.
    private Color? _contentColor;

    // Per-level paragraph / separation state (console: _inParagraph / _pendingBlockBreak).
    private bool _inParagraph;
    private bool _pendingBlockBreak;

    // Heading state (active only on the heading's own child context — the recipe owns
    // when it is set; console: _headingActive). Plain Text inside a heading renders in
    // the heading style.
    private bool _headingActive;

    // True when the recipe declared this context's content as preformatted code (console:
    // the code block context's kind styles its content as code): plain Text runs are
    // written monospace, and their leading spaces are content — the sink preserves them
    // (pre semantics).
    private bool _preformatted;

    /// <summary>
    /// Declares this context's content as preformatted code, set by the recipe on the child
    /// context it just created (console: the code block context's BlockKind.Code): plain
    /// Text runs render in the monospace family and their leading spaces are preserved as
    /// content, like an HTML &lt;pre&gt;.
    /// </summary>
    internal void InitializePreformatted() => _preformatted = true;

    /// <summary>
    /// Declares the color every run this context writes inherits (the recipe calls it on
    /// the child context it just created): the block paints its whole sub-document in one
    /// color, and the children this context creates in turn inherit it — the cascade a
    /// container's color gives its content in HTML.
    /// </summary>
    internal void InitializeContentColor(Color color) => _contentColor = color;

    /// <summary>The color this context's runs inherit, for recipes that create a context directly (null = none).</summary>
    internal Color? ContentColor => _contentColor;

    /// <summary>
    /// Creates a context; a context with a declared frame pushes it on open
    /// (console: the MarkdownBlockContext constructor pushes the block's left-side frame).
    /// </summary>
    internal SharedCoreContext(ISharedCoreWriter writer, MarkdownStyle style, FrameSpec? frame = null)
    {
        _writer = writer;
        _style = style;
        _frame = frame;

        if (frame is not null)
        {
            _writer.PushFrame(frame.Value);
        }
    }

    /// <summary>The typographic style, for block recipes that declare geometry from it.</summary>
    internal MarkdownStyle Style => _style;

    /// <summary>The output contract this context writes to, for recipes that stamp decoration around the sub-document's text.</summary>
    internal ISharedCoreWriter Writer => _writer;

    /// <summary>
    /// The heading's rendering state, set by the heading recipe on the child context it
    /// just created (console: InitializeHeading — private fields of the owning context):
    /// the style every run inside the heading takes (the recipe passes the bold weight).
    /// </summary>
    internal void InitializeHeading(FontStyleType fontStyle, int weight, Color color)
    {
        (_headingActive, _headingFontStyle, _headingWeight, _headingColor) = (true, fontStyle, weight, color);
    }

    // The heading state (console: _headingStyle).
    private FontStyleType _headingFontStyle;
    private int _headingWeight;
    private Color _headingColor = Colors.Black;

    /// <summary>
    /// Sets this context's pending block separation, so the next block written here (or,
    /// when this is a sub-document's context, the element that follows it in the parent)
    /// is preceded by exactly one blank line. The separation is the renderer's layout
    /// policy, not stream data: separator whitespace is ignored everywhere (see
    /// WriteTokenAsync), so every recipe sets the separation itself — deterministic,
    /// whatever line endings the stream carried (console model).
    /// </summary>
    internal void RequestBlockSeparation() => _pendingBlockBreak = true;

    /// <summary>
    /// Creates the child context of a sub-document block: same writer and style, the
    /// frame the recipe declares, and this context's inherited content color.
    /// </summary>
    internal SharedCoreContext CreateChild(FrameSpec frame) => new(_writer, _style, frame) { _contentColor = _contentColor };

    /// <summary>
    /// Resolves the pending block separation as a continuation: the separation is consumed
    /// and the current line is ended, without the blank-line separation — the block that
    /// follows continues this context's block (console: the item's nested-list continuation
    /// ends the item's line with EnsureNewLine instead of BlankLine). No-op when no
    /// separation is pending.
    /// </summary>
    internal void ContinueLine()
    {
        if (!_pendingBlockBreak)
        {
            return;
        }

        _pendingBlockBreak = false;
        _writer.EnsureNewLine();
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
        if (_headingActive && token.TokenType is MarkdownTokenType.Bold or MarkdownTokenType.Italic or MarkdownTokenType.BoldItalic or MarkdownTokenType.CodeInline or MarkdownTokenType.HtmlTag)
        {
            if (!string.IsNullOrEmpty(token.Value))
            {
                var runStyle = _style.GetStyle(token.TokenType).Style;
                _writer.Write(token.Value, runStyle, _headingWeight, _headingColor, monospace: token.TokenType is MarkdownTokenType.CodeInline or MarkdownTokenType.HtmlTag);
            }
            return;
        }

        // Write the block separation that follows a closed paragraph, before the next
        // token. It is intentionally omitted when the paragraph is the last token: the
        // break is dropped by Commit at end of content. A separator whitespace token
        // never fires it — in any context (the contract's single consumer rule for a box
        // renderer: whitespace-only Text between block tokens is separation, and the box
        // layout ignores it): the break waits for the next content token, or is dropped
        // at Commit. Firing on a separator would paint a blank line inside the current
        // frame wherever a container's sub-document ends with the line ending of its
        // last line — and at the root, the document's trailing newline would emit a
        // blank line at the end.
        if (_pendingBlockBreak && !(token.TokenType == MarkdownTokenType.Text && string.IsNullOrWhiteSpace(token.Value)))
        {
            _pendingBlockBreak = false;
            _writer.BlankLine();
        }

        switch (token.TokenType)
        {
            case MarkdownTokenType.ParagraphBlockStart:
                _inParagraph = true;
                break;

            case MarkdownTokenType.ParagraphBlockEnd:
                if (_inParagraph)
                {
                    _inParagraph = false;
                    _pendingBlockBreak = true;
                }
                break;

            case MarkdownTokenType.Text:
                // Newline/whitespace text outside a paragraph is block separation, not
                // content: it must never open an (empty) paragraph.
                if (!_inParagraph)
                {
                    if (string.IsNullOrWhiteSpace(token.Value))
                    {
                        break;
                    }

                    // A block that streams inline-only content (no ParagraphBlockStart)
                    // opens a paragraph lazily so the content is tracked as paragraph content.
                    _inParagraph = true;
                }

                var (fontStyle, weight, color) = _headingActive
                    ? (_headingFontStyle, _headingWeight, _headingColor)
                    : _style.GetStyle(MarkdownTokenType.Text);
                // The heading's own color wins; otherwise the inherited content color
                // (the recipe's cascade) paints the run.
                if (!_headingActive && _contentColor is { } inherited)
                {
                    color = inherited;
                }

                _writer.Write(token.Value, fontStyle, weight, color, monospace: _preformatted, preformatted: _preformatted);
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

                var (inlineStyle, inlineWeight, inlineColor) = _style.GetStyle(token.TokenType);
                _writer.Write(token.Value, inlineStyle, inlineWeight, _contentColor ?? inlineColor, monospace: false, decoration: _style.GetDecoration(token.TokenType));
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
                var (emojiStyle, emojiWeight, emojiColor) = _style.GetStyle(MarkdownTokenType.Emoji);
                _writer.Write(emojiText, emojiStyle, emojiWeight, _contentColor ?? emojiColor, monospace: false);
                break;

            case MarkdownTokenType.CodeInline:
                // Inline code: the value is the code text itself (no backticks), inside a
                // paragraph. It carries the plain-text style plus the monospace family
                // (POC: no dedicated code style yet).
                if (string.IsNullOrEmpty(token.Value))
                {
                    break;
                }

                var (codeStyle, codeWeight, codeColor) = _style.GetStyle(MarkdownTokenType.Text);
                _writer.Write(token.Value, codeStyle, codeWeight, _contentColor ?? codeColor, monospace: true);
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
                var (linkStyle, linkWeight, linkColor) = _style.GetStyle(MarkdownTokenType.Link);
                _writer.Write(linkText, linkStyle, linkWeight, linkColor, monospace: false, href: linkMeta.Url);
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
                var (imageStyle, imageWeight, imageColor) = _style.GetStyle(MarkdownTokenType.Link);
                _writer.WriteIcon(InlineIconKind.Picture, imageColor, imageMeta.Url);
                _writer.Write(imageLabel, imageStyle, imageWeight, imageColor, monospace: false, href: imageMeta.Url);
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

                var (htmlStyle, htmlWeight, htmlColor) = _style.GetStyle(MarkdownTokenType.HtmlTag);
                _writer.Write(token.Value, htmlStyle, htmlWeight, htmlColor, monospace: true);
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

                var (fnRefStyle, fnRefWeight, fnRefColor) = _style.GetStyle(MarkdownTokenType.FootnoteReference);
                _writer.Write($"[{footnoteRefMeta.Id}]", fnRefStyle, fnRefWeight, fnRefColor, monospace: false, decoration: SharedCoreDecoration.Superscript);
                break;

            case MarkdownTokenType.FootnoteDefinition:
                await Blocks.FootnoteDefinitionBlock.WriteAsync(this, token);
                break;

            case MarkdownTokenType.HorizontalRule:
                // The console ends any open line, writes the rule across the available
                // width, and ends it again; the separation before it comes from the
                // pending break like any other block (the tokenizer's separator newlines
                // are consumed above). No paragraph state is touched: a rule never opens
                // or closes one.
                _writer.FinishLine();
                _writer.HorizontalRule();
                _writer.FinishLine();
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
        if (_frame is not null)
        {
            _writer.FinishLine();
            _writer.PopFrame();
        }

        _pendingBlockBreak = false;
    }
}
