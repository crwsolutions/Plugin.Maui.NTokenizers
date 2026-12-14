using System.Text;
using Microsoft.Maui.Graphics;
using NTokenizers.Kotlin;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Standalone Kotlin source view: renders one Kotlin source on the shared rendering
/// core — no frame, no header — with the tokenizer's four semantic roles colored (keyword,
/// string, comment, number); everything else stays neutral. Renders from
/// <see cref="CodeStyles.Kotlin"/>; the same mapping powers fenced ```kotlin blocks in
/// <see cref="MarkdownView"/>.
/// </summary>
public sealed class KotlinView : CodeViewBase
{
    /// <summary>
    /// Parses the source with the Kotlin tokenizer and writes the monospace runs to
    /// this view's writer, colored from the registry style (read per token, so a restyle
    /// reaches the tokens that follow).
    /// </summary>
    protected override Task RunParseAsync(Stream stream, Encoding encoding, CancellationToken cancellationToken) =>
        KotlinTokenizer.Create().ParseAsync(stream, encoding, cancellationToken, token =>
        {
            Emit(token, CodeStyles.Kotlin, _queue);
            return Task.CompletedTask;
        });

    /// <summary>
    /// Writes a fenced ```kotlin block's tokens — the fenced-code recipe's dispatch arm
    /// calls this: the same role mapping and monospace runs as the standalone view.
    /// </summary>
    internal static Task WriteFencedAsync(KotlinCodeBlockMetadata metadata, KotlinStyle style, ISharedCoreWriter writer) =>
        metadata.ParseInlinesAsync(token =>
        {
            Emit(token, style, writer);
            return Task.CompletedTask;
        });

    private static void Emit(KotlinToken token, KotlinStyle style, ISharedCoreWriter writer)
    {
        if (string.IsNullOrEmpty(token.Value))
        {
            return;
        }

        writer.Write(token.Value, FontStyleType.Normal, FontWeights.Normal, ColorFor(token.TokenType, style), monospace: true, preformatted: true);
    }

    /// <summary>
    /// Maps the Kotlin tokenizer's token types to the four semantic roles; identifiers,
    /// operators and punctuation stay neutral — color carries meaning, grammar gets none.
    /// </summary>
    internal static Color ColorFor(KotlinTokenType tokenType, KotlinStyle style) => tokenType switch
    {
        KotlinTokenType.Keyword or KotlinTokenType.Boolean or KotlinTokenType.Null => style.Keyword, // the literals read as keywords
        KotlinTokenType.StringValue or KotlinTokenType.CharValue => style.StringValue, // a character literal reads as a string
        KotlinTokenType.Comment => style.Comment,
        KotlinTokenType.Number => style.Number,
        _ => Colors.Black,
    };
}