using NTokenizers.Markdown;
using NTokenizers.Markdown.Metadata;

namespace Plugin.Maui.NTokenizers.Internal.SharedCore.Blocks;

/// <summary>
/// The footnote definition block recipe (block-recipe architecture — one file per heavy
/// block family): since NTokenizers 10.0.0-local.6 the definition is a real container —
/// the token's value is empty and its <see cref="FootnoteDefinitionMetadata"/> streams
/// the content as a full markdown sub-document (paragraphs, lists, inline markup),
/// ending at a blank line, the start of the next definition, or end of stream.
///
/// Model decisions beyond the console (which has no dedicated footnote handling, only
/// Pink1 styles): a short rule above the definition (the GitHub-style footnote separator,
/// width capped by <see cref="MarkdownStyle.FootnoteRuleWidth"/>), then the '[id]:'
/// marker on a gutter frame — the list-item frame shape, caret stripped like the
/// reference — with the content rendered in <see cref="MarkdownStyle.FootnoteColor"/>.
/// The color cascades through the whole sub-document (the context's content color),
/// the way the container's color cascades in HTML; links keep the link color.
/// </summary>
internal static class FootnoteDefinitionBlock
{
    /// <summary>
    /// Writes the definition: the separator rule, then the content through a child
    /// context that owns the marker frame and the definition's color. The definition
    /// sets the separation that follows it — consecutive definitions arrive without
    /// separator whitespace between them (the content reader hands the next definition
    /// line to the parent), so the separation is synthesized (deterministic, console
    /// model).
    /// </summary>
    internal static async Task WriteAsync(SharedCoreContext context, MarkdownToken token)
    {
        if (token.Metadata is not FootnoteDefinitionMetadata metadata)
        {
            return;
        }

        var footnoteColor = context.Style.GetStyle(MarkdownTokenType.FootnoteDefinition).Color;

        // The GitHub-style footnote separator: a short rule above the definition.
        context.Writer.HorizontalRule((float)context.Style.FootnoteRuleWidth);

        // The marker gutter frame (the list item's frame shape): '[id]:' on the first
        // content line, gutter whitespace of the same width on continuation lines —
        // painted in the definition's color so the marker cascades with its content.
        var child = context.CreateChild(new FrameSpec(
            Width: 0,
            ContributesBarLevel: false,
            Marker: $"[{metadata.Id}]:",
            MarkerColor: footnoteColor));
        child.InitializeContentColor(footnoteColor);

        await metadata.ParseInlinesAsync(child.WriteTokenAsync);
        child.Commit();

        context.RequestBlockSeparation();
    }
}