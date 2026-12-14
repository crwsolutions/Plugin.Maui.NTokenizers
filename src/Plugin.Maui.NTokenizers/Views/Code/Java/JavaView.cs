using System.Text;
using Microsoft.Maui.Graphics;
using NTokenizers.Java;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Standalone Java source view: renders one Java source on the shared rendering
/// core — no frame, no header — with the tokenizer's four semantic roles colored (keyword,
/// string, comment, number); everything else stays neutral. Renders from
/// <see cref="CodeStyles.Java"/>; the same mapping powers fenced ```java blocks in
/// <see cref="MarkdownView"/>.
/// </summary>
public sealed class JavaView : CodeViewBase
{
    /// <summary>
    /// Parses the source with the Java tokenizer and writes the monospace runs to
    /// this view's writer, colored from the registry style (read per token, so a restyle
    /// reaches the tokens that follow).
    /// </summary>
    protected override Task RunParseAsync(Stream stream, Encoding encoding, CancellationToken cancellationToken) =>
        JavaTokenizer.Create().ParseAsync(stream, encoding, cancellationToken, token =>
        {
            Emit(token, CodeStyles.Java, _queue);
            return Task.CompletedTask;
        });

    /// <summary>
    /// Writes a fenced ```java block's tokens — the fenced-code recipe's dispatch arm
    /// calls this: the same role mapping and monospace runs as the standalone view.
    /// </summary>
    internal static Task WriteFencedAsync(JavaCodeBlockMetadata metadata, JavaStyle style, ISharedCoreWriter writer) =>
        metadata.ParseInlinesAsync(token =>
        {
            Emit(token, style, writer);
            return Task.CompletedTask;
        });

    private static void Emit(JavaToken token, JavaStyle style, ISharedCoreWriter writer)
    {
        if (string.IsNullOrEmpty(token.Value))
        {
            return;
        }

        writer.Write(token.Value, FontStyleType.Normal, FontWeights.Normal, ColorFor(token.TokenType, style), monospace: true, preformatted: true);
    }

    /// <summary>
    /// Maps the Java tokenizer's token types to the four semantic roles; identifiers,
    /// operators and punctuation stay neutral — color carries meaning, grammar gets none.
    /// </summary>
    internal static Color ColorFor(JavaTokenType tokenType, JavaStyle style) => tokenType switch
    {
        JavaTokenType.Keyword or JavaTokenType.Boolean or JavaTokenType.Null => style.Keyword, // the literals read as keywords
        JavaTokenType.StringValue or JavaTokenType.CharValue => style.StringValue, // a character literal reads as a string
        JavaTokenType.Comment => style.Comment,
        JavaTokenType.Number => style.Number,
        _ => Colors.Black,
    };
}