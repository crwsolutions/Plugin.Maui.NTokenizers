using System.Text;
using Microsoft.Maui.Graphics;
using NTokenizers.Go;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Standalone Go source view: renders one Go source on the shared rendering
/// core — no frame, no header — with the tokenizer's four semantic roles colored (keyword,
/// string, comment, number); everything else stays neutral. Renders from
/// <see cref="CodeStyles.Go"/>; the same mapping powers fenced ```go blocks in
/// <see cref="MarkdownView"/>.
/// </summary>
public sealed class GoView : CodeViewBase
{
    /// <summary>
    /// Parses the source with the Go tokenizer and writes the monospace runs to
    /// this view's writer, colored from the registry style (read per token, so a restyle
    /// reaches the tokens that follow).
    /// </summary>
    protected override Task RunParseAsync(Stream stream, Encoding encoding, CancellationToken cancellationToken) =>
        GoTokenizer.Create().ParseAsync(stream, encoding, cancellationToken, token =>
        {
            Emit(token, CodeStyles.Go, _queue);
            return Task.CompletedTask;
        });

    /// <summary>
    /// Writes a fenced ```go block's tokens — the fenced-code recipe's dispatch arm
    /// calls this: the same role mapping and monospace runs as the standalone view.
    /// </summary>
    internal static Task WriteFencedAsync(GoCodeBlockMetadata metadata, GoStyle style, ISharedCoreWriter writer) =>
        metadata.ParseInlinesAsync(token =>
        {
            Emit(token, style, writer);
            return Task.CompletedTask;
        });

    private static void Emit(GoToken token, GoStyle style, ISharedCoreWriter writer)
    {
        if (string.IsNullOrEmpty(token.Value))
        {
            return;
        }

        writer.Write(token.Value, FontStyleType.Normal, FontWeights.Normal, ColorFor(token.TokenType, style), monospace: true, preformatted: true);
    }

    /// <summary>
    /// Maps the Go tokenizer's token types to the four semantic roles; identifiers,
    /// operators and punctuation stay neutral — color carries meaning, grammar gets none.
    /// </summary>
    internal static Color ColorFor(GoTokenType tokenType, GoStyle style) => tokenType switch
    {
        GoTokenType.Keyword or GoTokenType.Boolean or GoTokenType.Null => style.Keyword, // the literals read as keywords
        GoTokenType.StringValue or GoTokenType.CharValue => style.StringValue, // a character literal reads as a string
        GoTokenType.Comment => style.Comment,
        GoTokenType.Number => style.Number,
        _ => Colors.Black,
    };
}