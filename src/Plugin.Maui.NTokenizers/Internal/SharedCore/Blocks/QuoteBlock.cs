using NTokenizers.Markdown;
using NTokenizers.Markdown.Metadata;

namespace Plugin.Maui.NTokenizers.Internal.SharedCore.Blocks;

/// <summary>
/// The blockquote block recipe (block-recipe architecture — one file per heavy block
/// family): sub-document dispatch, frame declaration and commit semantics in one place.
/// The quote is a frame-family block (console: <c>BlockKind.Quote</c>): it owns a
/// left-side frame, and its commit is "finish the line, pop the frame" — expressed
/// generically through the context/writer contract. The core never branches on the
/// quote; this recipe declares the frame it owns.
/// </summary>
internal static class QuoteBlock
{
    /// <summary>
    /// Writes the blockquote sub-document: the quoted content streams through a child
    /// context that owns the quote frame; nested quotes recurse into the same recipe, so
    /// frames nest with the document. The parent sets its pending block separation first,
    /// so the element that follows the quote gets the uniform blank-line separation — the
    /// renderer synthesizes it (the separator whitespace the stream carries is ignored,
    /// the box rule), deterministically whatever line endings landed where (console model).
    /// </summary>
    internal static async Task WriteAsync(SharedCoreContext context, MarkdownToken token)
    {
        if (token.Metadata is not BlockquoteMetadata metadata)
        {
            return;
        }

        context.RequestBlockSeparation();

        var child = context.CreateChild(DeclareFrame(context.Style));
        await metadata.ParseInlinesAsync(child.WriteTokenAsync);
        child.Commit();
    }

    /// <summary>
    /// The frame a blockquote declares: one bar region per nesting level — indent + bar
    /// width + padding of prefix width — contributing one bar level to the lines beneath.
    /// </summary>
    private static FrameSpec DeclareFrame(MarkdownStyle style) => new(
        (float)(style.BlockquoteIndent + style.BlockquoteBarWidth + style.BlockquotePadding),
        ContributesBarLevel: true);
}