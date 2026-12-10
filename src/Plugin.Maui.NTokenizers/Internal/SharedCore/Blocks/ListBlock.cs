using NTokenizers.Markdown;
using NTokenizers.Markdown.Metadata;

namespace Plugin.Maui.NTokenizers.Internal.SharedCore.Blocks;

/// <summary>
/// The list block recipe (block-recipe architecture — one file per heavy block family):
/// sub-document dispatch and frame declaration in one place. The list shares the quote's
/// frame-family shape (console: <c>BlockKind.Item</c>) but with a different decoration:
/// the frame is a text gutter — the item's marker on its first line, gutter whitespace
/// of the same width on the continuation lines — and contributes no bar level.
///
/// Lists are flat: <c>ListStart</c> and <c>ListEnd</c> are not sub-documents. ListStart
/// carries no geometry — its console behavior is the continuation state reset, which the
/// item wrapper below owns — so it stays in the core's default case. ListEnd sets the
/// receiving context's pending block separation (<see cref="WriteListEnd"/>).
///
/// Each item is a sub-document: its content streams through the child context that owns
/// the marker frame (pushed on open, popped on commit — the frame-family commit), so
/// nested lists recurse into the same recipe and the frames nest with the document
/// (console: MarkdownBlockContext.WriteListItem).
/// </summary>
internal static class ListBlock
{
    /// <summary>
    /// Writes one list item: the marker text becomes the item's frame, and the item's
    /// content streams through the child context that owns it. A list that follows the
    /// item's own paragraph is a continuation of the item, not a sibling block
    /// (console: <c>_awaitingNestedList</c>): the pending separation defers across the
    /// separator whitespace (the context ignores separator whitespace everywhere), and
    /// the nested list's start ends the item's line instead of emitting the blank line.
    /// </summary>
    internal static async Task WriteItemAsync(SharedCoreContext context, MarkdownToken token, bool ordered)
    {
        if (token.Metadata is not ListMarkerBase markerMeta)
        {
            return;
        }

        var marker = CreateMarker(markerMeta, ordered);
        if (marker is null)
        {
            return;
        }

        var child = context.CreateChild(DeclareFrame(marker, context.ContentColor));
        var itemParagraphClosed = false;

        await markerMeta.ParseInlinesAsync(async sub =>
        {
            if (sub.TokenType == MarkdownTokenType.ListStart && itemParagraphClosed)
            {
                // The nested list continues the item: end the item's line (its marker
                // frame moves to its gutter form) without the blank-line separation
                // (console: EnsureNewLine instead of BlankLine).
                child.ContinueLine();
            }

            await child.WriteTokenAsync(sub);

            // The continuation window covers the item's own closed paragraph and the
            // separation whitespace that may follow it; any other content token closes
            // it (console: the pending state survives deferToNestedList, never longer).
            if (!(sub.TokenType == MarkdownTokenType.Text && string.IsNullOrWhiteSpace(sub.Value)))
            {
                itemParagraphClosed = sub.TokenType == MarkdownTokenType.ParagraphBlockEnd;
            }
        });

        child.Commit();
    }

    /// <summary>
    /// A completed list sets the receiving context's pending block separation, so the
    /// element that follows the list gets the uniform blank-line separation (console:
    /// ListEnd sets the pending block break; the stream carries no separator after
    /// ListEnd — the blank line that ends the list surfaces before it). The items
    /// already ended their lines on their commit; the frame stack is already balanced.
    /// </summary>
    internal static void WriteListEnd(SharedCoreContext context) => context.RequestBlockSeparation();

    // The item's marker text: the number as written and the delimiter; the bullet is the
    // glyph itself. No padding — the gutter's fixed cell (two columns, the widest cell a
    // list produces below 100) is the sink's, and a marker wider than the cell (100+)
    // extends the gutter by its own width, shifting the content as agreed. The gap to the
    // content is the gutter's fixed whitespace, added by the sink (it owns the
    // measurement) — not part of the stamped marker text.
    private static string? CreateMarker(ListMarkerBase metadata, bool ordered)
    {
        if (ordered)
        {
            return metadata is OrderedListItemMetadata orderedMeta
                ? $"{orderedMeta.Number}{orderedMeta.Marker}"
                : null;
        }

        return metadata is ListItemMetadata unorderedMeta
            ? unorderedMeta.Marker.ToString()
            : null;
    }

    /// <summary>
    /// The frame an item declares: a fixed-width text gutter — the marker on the item's
    /// first line, gutter whitespace of the same width on its continuation lines —
    /// contributing no bar level. The gutter is a fixed cell (two body-font columns —
    /// the widest marker below 100 — or the marker's own width when wider) plus a minimum
    /// gap to the content (the sink measures both; only the layout pass knows the font
    /// metrics), so every item's content starts at the same column whatever its marker
    /// (bullet, '1.', '22)'). Beyond two digits the text shifts by design. The marker
    /// takes the context's inherited content color, so a list inside a block that paints
    /// its content in one color cascades the marker with it.
    /// </summary>
    private static FrameSpec DeclareFrame(string marker, Microsoft.Maui.Graphics.Color? markerColor) => new(
        Width: 0,
        ContributesBarLevel: false,
        Marker: marker,
        MarkerColor: markerColor);
}