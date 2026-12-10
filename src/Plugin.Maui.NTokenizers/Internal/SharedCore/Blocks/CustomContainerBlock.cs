using NTokenizers.Markdown;
using NTokenizers.Markdown.Metadata;

namespace Plugin.Maui.NTokenizers.Internal.SharedCore.Blocks;

/// <summary>
/// The custom container block recipe (block-recipe architecture — one file per heavy
/// block family): sub-document dispatch and frame declaration in one place. The
/// container (<c>::: name</c>) is a frame-family block like the quote — the same left-side
/// geometry (indent + bar + padding) — but its frame additionally declares a band: the
/// palette's light background across the container's width and its accent color at the
/// left edge, painted by the renderer per contiguous run of the container's lines
/// (straight-edged, no rounded corners — a model decision, see AGENTS.md). The frame
/// contributes no bar level: the band paints its own accent, so the generic bar mechanism
/// is left untouched.
///
/// Model decision beyond the console (which has no container handling, only a token
/// style): the palette comes from <see cref="MarkdownStyle.CustomContainerPalettes"/> —
/// the built-in set mirrors the NTokenizers ToHtml callout palette — and an unknown
/// name renders with the style's default palette, so it still reads as a container.
/// </summary>
internal static class CustomContainerBlock
{
    /// <summary>
    /// Writes the container sub-document: the content streams as a full markdown
    /// sub-document (paragraphs, block constructs and nested containers) through the
    /// child context that owns the banded frame — nested containers recurse into this
    /// recipe, so boxes nest with the document. The parent sets its pending block
    /// separation first, so the element that follows the container gets the uniform
    /// blank-line separation — synthesized by the renderer (separator whitespace is
    /// ignored, the box rule), deterministically (console model). An empty container
    /// writes no line and paints no box.
    /// </summary>
    internal static async Task WriteAsync(SharedCoreContext context, MarkdownToken token)
    {
        if (token.Metadata is not CustomContainerMetadata metadata)
        {
            return;
        }

        context.RequestBlockSeparation();

        var child = context.CreateChild(DeclareFrame(context.Style, metadata.Name));
        await metadata.ParseInlinesAsync(child.WriteTokenAsync);
        child.Commit();
    }

    /// <summary>
    /// The frame a container declares: the quote's left-side geometry (so a container's
    /// content column matches a quote's) plus the name's palette as the band. No bar
    /// level — the band paints the accent itself.
    /// </summary>
    private static FrameSpec DeclareFrame(MarkdownStyle style, string name)
    {
        var palette = style.ResolveContainerPalette(name);
        return new FrameSpec(
            (float)(style.BlockquoteIndent + style.BlockquoteBarWidth + style.BlockquotePadding),
            ContributesBarLevel: false,
            BandBackground: palette.Background,
            BandAccent: palette.Accent);
    }
}