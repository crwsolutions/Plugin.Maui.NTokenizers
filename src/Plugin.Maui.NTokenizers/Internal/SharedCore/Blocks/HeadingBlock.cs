using NTokenizers.Markdown;
using NTokenizers.Markdown.Metadata;

namespace Plugin.Maui.NTokenizers.Internal.SharedCore.Blocks;

/// <summary>
/// The heading block recipe (block-recipe architecture — one file per heavy block
/// family): sub-document dispatch and frame declaration in one place. The heading is a
/// sub-document (console: MarkdownBlockContext.WriteHeading): its text streams through
/// a child context that declares a frame carrying the level's text scale — no prefix,
/// no bar — so the lines the heading writes are painted at the scaled size.
///
/// Model decision (2026-12-05, beyond the console): every heading level renders bold,
/// with no literal "**" decoration and no "=" / "-" separator line — the console's
/// FinalizeHeading underline and its level-1 "** " text decoration are deliberately
/// not ported; the size scale and the bold weight carry the heading.
/// </summary>
internal static class HeadingBlock
{
    /// <summary>The breathing room under a heading line (points) — see <see cref="DeclareFrame"/>.</summary>
    private const float BottomMargin = 6f;

    /// <summary>
    /// Writes the heading sub-document: the level's text scale as a frame, the text in
    /// the bold heading weight (all inline decorations stream through in it), then the
    /// child commits (ends the line, pops the frame, drops the pending separation).
    /// </summary>
    internal static async Task WriteAsync(SharedCoreContext context, MarkdownToken token)
    {
        if (token.Metadata is not HeadingMetadata metadata)
        {
            return;
        }

        var body = context.Style.GetStyle(MarkdownTokenType.Text);
        var child = context.CreateChild(DeclareFrame(context.Style, metadata.Level));
        child.InitializeHeading(body.Style, (int)Microsoft.Maui.Graphics.FontWeights.Bold, body.Color);

        await metadata.ParseInlinesAsync(child.WriteTokenAsync);

        child.Commit();
    }

    /// <summary>
    /// The frame a heading declares: no prefix and no bar level — only the level's text
    /// scale and a small bottom margin, which the sink stamps on the lines the heading
    /// writes (the renderer paints at the stamped scale). The console renders level 1
    /// bigger than 2-4, which are bigger than 5+ (MarkdownHeadingStyles); these ratios
    /// are the light-theme equivalents of its level classes. The bottom margin is a
    /// model decision: a scaled line box leaves the glyphs almost touching the next
    /// line, so consecutive headings get breathing room.
    /// </summary>
    private static FrameSpec DeclareFrame(MarkdownStyle style, int level) => new(
        Width: 0,
        ContributesBarLevel: false,
        LineScale: level switch
        {
            1 => (float)style.Heading1Scale,
            >= 2 and <= 4 => (float)style.Heading2To4Scale,
            _ => (float)style.Heading5AndAboveScale,
        },
        BottomMargin: BottomMargin);
}