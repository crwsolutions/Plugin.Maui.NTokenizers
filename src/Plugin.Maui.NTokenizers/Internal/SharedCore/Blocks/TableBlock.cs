using NTokenizers.Markdown;
using NTokenizers.Markdown.Metadata;

namespace Plugin.Maui.NTokenizers.Internal.SharedCore.Blocks;

/// <summary>
/// The table block recipe (block-recipe architecture — one file per heavy block family):
/// the first region-family block. Where the frame-family blocks decorate the line stream,
/// the table owns an exclusive output region: the recipe stamps the region's lifecycle
/// events (<c>TableEvent</c> ops — Open/Row/Cell/Alignments/Close) around the sub-parse,
/// and the cell content streams through a frameless child context whose inline dispatch
/// (bold, code, links, emoji, image icon, decorations) writes regular Write ops that the
/// sink routes into the open region's current cell — zero duplicated inline logic. All
/// table geometry lives in the sink's region slot and the layout engine.
///
/// The table's last row ending is separation in the stream (the row grid itself stays
/// structure), but the renderer synthesizes separation anyway — separator whitespace is
/// ignored, the box rule — so the recipe sets the pending block separation itself, like
/// fences and indented code. The three structural tokens (TableRow/TableCell/
/// TableAlignments) never reach a context — the recipe consumes them inside the
/// sub-parse; the header is simply row 0 (the tokenizer does not mark it).
/// </summary>
internal static class TableBlock
{
    /// <summary>
    /// Writes the table: the region opens, the rows and cells stream as events with
    /// their inline content between them, and the region closes when the sub-parse ends.
    /// </summary>
    internal static async Task WriteAsync(SharedCoreContext context, MarkdownToken token)
    {
        if (token.Metadata is not TableMetadata meta)
        {
            return;
        }

        // The renderer synthesizes the separation (the table's last row ending arrives
        // as separator whitespace, which the box layout ignores): the block sets it
        // itself, like fences and indented code.
        context.RequestBlockSeparation();

        var writer = context.Writer;
        writer.TableEvent(SharedCoreTableEventKind.Open);

        // Cell content streams through a frameless child context: its inline dispatch
        // writes Write ops that the sink routes into the open region's current cell.
        // It inherits the enclosing context's content color (a table inside a block that
        // paints its content in one color cascades with it).
        var cells = new SharedCoreContext(writer, context.Style);
        if (context.ContentColor is { } inherited)
        {
            cells.InitializeContentColor(inherited);
        }

        await meta.ParseInlinesAsync(async sub =>
        {
            switch (sub.TokenType)
            {
                case MarkdownTokenType.TableAlignments:
                    writer.TableEvent(SharedCoreTableEventKind.Alignments, meta.Alignments?.ToArray());
                    break;
                case MarkdownTokenType.TableRow:
                    writer.TableEvent(SharedCoreTableEventKind.Row);
                    break;
                case MarkdownTokenType.TableCell:
                    writer.TableEvent(SharedCoreTableEventKind.Cell);
                    break;
                default:
                    await cells.WriteTokenAsync(sub);
                    break;
            }
        });

        writer.TableEvent(SharedCoreTableEventKind.Close);
    }
}