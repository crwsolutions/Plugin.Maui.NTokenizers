using System.Text;
using Microsoft.Maui.Graphics;
using NTokenizers.Css;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Standalone CSS source view: renders one CSS source on the shared rendering
/// core — no frame, no header — with the tokenizer's four semantic roles colored (keyword,
/// string, comment, number); everything else stays neutral. Renders from
/// <see cref="CodeStyles.Css"/>; the same mapping powers fenced ```css blocks in
/// <see cref="MarkdownView"/>.
/// </summary>
public sealed class CssView : CodeViewBase
{
    /// <summary>
    /// Parses the source with the CSS tokenizer and writes the monospace runs to
    /// this view's writer, colored from the registry style (read per token, so a restyle
    /// reaches the tokens that follow).
    /// </summary>
    protected override Task RunParseAsync(Stream stream, Encoding encoding, CancellationToken cancellationToken) =>
        CssTokenizer.Create().ParseAsync(stream, encoding, cancellationToken, token =>
        {
            Emit(token, CodeStyles.Css, _queue);
            return Task.CompletedTask;
        });

    /// <summary>
    /// Writes a fenced ```css block's tokens — the fenced-code recipe's dispatch arm
    /// calls this: the same role mapping and monospace runs as the standalone view.
    /// </summary>
    internal static Task WriteFencedAsync(CssCodeBlockMetadata metadata, CssStyle style, ISharedCoreWriter writer) =>
        metadata.ParseInlinesAsync(token =>
        {
            Emit(token, style, writer);
            return Task.CompletedTask;
        });

    private static void Emit(CssToken token, CssStyle style, ISharedCoreWriter writer)
    {
        if (string.IsNullOrEmpty(token.Value))
        {
            return;
        }

        writer.Write(token.Value, FontStyleType.Normal, FontWeights.Normal, ColorFor(token.TokenType, style), monospace: true, preformatted: true);
    }

    /// <summary>
    /// Maps the CSS tokenizer's token types to the four semantic roles; identifiers,
    /// operators and punctuation stay neutral — color carries meaning, grammar gets none.
    /// </summary>
    internal static Color ColorFor(CssTokenType tokenType, CssStyle style) => tokenType switch
    {
        CssTokenType.Selector or CssTokenType.PropertyName or CssTokenType.AtRule => style.Keyword,
        CssTokenType.StringValue => style.StringValue,
        CssTokenType.Comment => style.Comment,
        CssTokenType.Number => style.Number,
        _ => Colors.Black,
    };
}