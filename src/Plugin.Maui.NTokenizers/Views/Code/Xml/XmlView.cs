using System.Text;
using Microsoft.Maui.Graphics;
using NTokenizers.Xml;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Standalone XML source view: renders one XML source on the shared rendering
/// core — no frame, no header — with the tokenizer's four semantic roles colored (keyword,
/// string, comment, number); everything else stays neutral. Renders from
/// <see cref="CodeStyles.Xml"/>; the same mapping powers fenced ```xml blocks in
/// <see cref="MarkdownView"/>.
/// </summary>
public sealed class XmlView : CodeViewBase
{
    /// <summary>
    /// Parses the source with the XML tokenizer and writes the monospace runs to
    /// this view's writer, colored from the registry style (read per token, so a restyle
    /// reaches the tokens that follow).
    /// </summary>
    protected override Task RunParseAsync(Stream stream, Encoding encoding, CancellationToken cancellationToken) =>
        XmlTokenizer.Create().ParseAsync(stream, encoding, cancellationToken, token =>
        {
            Emit(token, CodeStyles.Xml, _queue);
            return Task.CompletedTask;
        });

    /// <summary>
    /// Writes a fenced ```xml block's tokens — the fenced-code recipe's dispatch arm
    /// calls this: the same role mapping and monospace runs as the standalone view.
    /// </summary>
    internal static Task WriteFencedAsync(XmlCodeBlockMetadata metadata, XmlStyle style, ISharedCoreWriter writer) =>
        metadata.ParseInlinesAsync(token =>
        {
            Emit(token, style, writer);
            return Task.CompletedTask;
        });

    private static void Emit(XmlToken token, XmlStyle style, ISharedCoreWriter writer)
    {
        if (string.IsNullOrEmpty(token.Value))
        {
            return;
        }

        writer.Write(token.Value, FontStyleType.Normal, FontWeights.Normal, ColorFor(token.TokenType, style), monospace: true, preformatted: true);
    }

    /// <summary>
    /// Maps the XML tokenizer's token types to the four semantic roles; identifiers,
    /// operators and punctuation stay neutral — color carries meaning, grammar gets none.
    /// </summary>
    internal static Color ColorFor(XmlTokenType tokenType, XmlStyle style) => tokenType switch
    {
        XmlTokenType.ElementName => style.Keyword,
        XmlTokenType.AttributeValue => style.StringValue,
        XmlTokenType.Comment => style.Comment,
        _ => Colors.Black,
    };
}