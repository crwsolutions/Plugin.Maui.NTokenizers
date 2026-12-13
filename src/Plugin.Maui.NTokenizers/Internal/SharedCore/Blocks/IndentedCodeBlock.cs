using NTokenizers.Markdown;
using NTokenizers.Markdown.Metadata;

namespace Plugin.Maui.NTokenizers.Internal.SharedCore.Blocks;

/// <summary>
/// The indented code block recipe (block-recipe architecture — one file per heavy block
/// family): sub-document dispatch and frame declaration in one place. The block is a
/// pre block: its content is plain text (the tokenizer parses no inline syntax) and
/// renders as monospace runs with preserved whitespace, on a light gray band
/// (<see cref="MarkdownStyle.CodeBlockBackground"/>) with the content inset — no bar and
/// no label. The frame also serves the frame-family commit: it makes Commit finish the
/// block's final line (the code's last line may lack its trailing newline).
///
/// Model decisions beyond the console (which renders code with a "code:" label and a code
/// border frame): the label and the border are terminal artifacts — a rendered view does
/// not need to announce the region — so the recipe carries no label; the gray band is this
/// renderer's addition (the user's request, 2026-12-06), the console's code region has no
/// background. The pre semantics (indentation preserved, including the deeper indentation
/// beyond the block's four columns) match the console, which writes the code text
/// verbatim.
/// </summary>
internal static class IndentedCodeBlock
{
    /// <summary>The content's inset from the band's left and right edges (points) — see <see cref="DeclareFrame"/>.</summary>
    private const float Padding = 6f;

    /// <summary>
    /// Writes the indented code block: the content streams through a child context that
    /// declares preformatted (monospace) content on the banded frame. The block's last
    /// line ending is separation, not content (the contract moved it out of the content
    /// token), and the parent sets its pending block separation — the renderer
    /// synthesizes it (separator whitespace is ignored, the box rule), so the element
    /// that follows the block gets the uniform blank-line separation deterministically.
    /// The separation blank lines are emitted at the parent — outside the frame — so the
    /// band covers exactly the code lines.
    /// </summary>
    internal static async Task WriteAsync(SharedCoreContext context, MarkdownToken token)
    {
        if (token.Metadata is not IndentedCodeBlockMetadata metadata)
        {
            return;
        }

        context.RequestBlockSeparation();

        var child = context.CreateChild(DeclareFrame(context.Style));
        child.InitializePreformatted();

        await metadata.ParseInlinesAsync(child.WriteTokenAsync);
        child.Commit();
    }

    /// <summary>
    /// The frame a code block declares: the style's code background as the band — the
    /// accent falls back to the background, so the box has no visible edge bar — with
    /// the content inset by <see cref="Padding"/> on both sides (the band itself runs
    /// to the edges). No bar level: the band is the decoration. The frame is a pan
    /// group: the code does not wrap and an over-wide block pans horizontally — the
    /// band stays viewport-width (chrome, not content). <see cref="MarkdownStyle.WrapCode"/>
    /// reinterprets the frame's wide content as wrapped at prose granularity.
    /// </summary>
    private static FrameSpec DeclareFrame(MarkdownStyle style) => new(
        Width: Padding,
        ContributesBarLevel: false,
        BandBackground: style.CodeBlockBackground,
        RightInset: Padding,
        IsPanGroup: true);
}