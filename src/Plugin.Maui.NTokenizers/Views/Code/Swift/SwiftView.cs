using System.Text;
using Microsoft.Maui.Graphics;
using NTokenizers.Swift;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Standalone Swift source view: renders one Swift source on the shared rendering
/// core — no frame, no header — with the tokenizer's four semantic roles colored (keyword,
/// string, comment, number); everything else stays neutral. Renders from
/// <see cref="CodeStyles.Swift"/>; the same mapping powers fenced ```swift blocks in
/// <see cref="MarkdownView"/>.
/// </summary>
public sealed class SwiftView : CodeViewBase
{
    /// <summary>
    /// Parses the source with the Swift tokenizer and writes the monospace runs to
    /// this view's writer, colored from the registry style (read per token, so a restyle
    /// reaches the tokens that follow).
    /// </summary>
    protected override Task RunParseAsync(Stream stream, Encoding encoding, CancellationToken cancellationToken) =>
        SwiftTokenizer.Create().ParseAsync(stream, encoding, cancellationToken, token =>
        {
            Emit(token, CodeStyles.Swift, _queue);
            return Task.CompletedTask;
        });

    /// <summary>
    /// Writes a fenced ```swift block's tokens — the fenced-code recipe's dispatch arm
    /// calls this: the same role mapping and monospace runs as the standalone view.
    /// </summary>
    internal static Task WriteFencedAsync(SwiftCodeBlockMetadata metadata, SwiftStyle style, ISharedCoreWriter writer) =>
        metadata.ParseInlinesAsync(token =>
        {
            Emit(token, style, writer);
            return Task.CompletedTask;
        });

    private static void Emit(SwiftToken token, SwiftStyle style, ISharedCoreWriter writer)
    {
        if (string.IsNullOrEmpty(token.Value))
        {
            return;
        }

        writer.Write(token.Value, FontStyleType.Normal, FontWeights.Normal, ColorFor(token.TokenType, style), monospace: true, preformatted: true);
    }

    /// <summary>
    /// Maps the Swift tokenizer's token types to the four semantic roles; identifiers,
    /// operators and punctuation stay neutral — color carries meaning, grammar gets none.
    /// </summary>
    internal static Color ColorFor(SwiftTokenType tokenType, SwiftStyle style) => tokenType switch
    {
        SwiftTokenType.Keyword or SwiftTokenType.Boolean or SwiftTokenType.Null => style.Keyword, // the literals read as keywords
        SwiftTokenType.StringValue or SwiftTokenType.CharValue => style.StringValue, // a character literal reads as a string
        SwiftTokenType.Comment => style.Comment,
        SwiftTokenType.Number => style.Number,
        _ => Colors.Black,
    };
}