using System.Text;
using Microsoft.Maui.Graphics;
using NTokenizers.C;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Standalone C source view: renders one C source on the shared rendering
/// core — no frame, no header — with the tokenizer's four semantic roles colored (keyword,
/// string, comment, number); everything else stays neutral. Renders from
/// <see cref="CodeStyles.C"/>; the same mapping powers fenced ```c blocks in
/// <see cref="MarkdownView"/>.
/// </summary>
public sealed class CView : CodeViewBase
{
    /// <summary>
    /// Parses the source with the C tokenizer and writes the monospace runs to
    /// this view's writer, colored from the registry style (read per token, so a restyle
    /// reaches the tokens that follow).
    /// </summary>
    protected override Task RunParseAsync(Stream stream, Encoding encoding, CancellationToken cancellationToken) =>
        CTokenizer.Create().ParseAsync(stream, encoding, cancellationToken, token =>
        {
            Emit(token, CodeStyles.C, _queue);
            return Task.CompletedTask;
        });

    /// <summary>
    /// Writes a fenced ```c block's tokens — the fenced-code recipe's dispatch arm
    /// calls this: the same role mapping and monospace runs as the standalone view.
    /// </summary>
    internal static Task WriteFencedAsync(CCodeBlockMetadata metadata, CStyle style, ISharedCoreWriter writer) =>
        metadata.ParseInlinesAsync(token =>
        {
            Emit(token, style, writer);
            return Task.CompletedTask;
        });

    private static void Emit(CToken token, CStyle style, ISharedCoreWriter writer)
    {
        if (string.IsNullOrEmpty(token.Value))
        {
            return;
        }

        writer.Write(token.Value, FontStyleType.Normal, FontWeights.Normal, ColorFor(token.TokenType, style), monospace: true, preformatted: true);
    }

    /// <summary>
    /// Maps the C tokenizer's token types to the four semantic roles; identifiers,
    /// operators and punctuation stay neutral — color carries meaning, grammar gets none.
    /// </summary>
    internal static Color ColorFor(CTokenType tokenType, CStyle style) => tokenType switch
    {
        CTokenType.Keyword or CTokenType.Preprocessor => style.Keyword, // preprocessor directives read as keywords
        CTokenType.StringValue or CTokenType.CharValue => style.StringValue, // a character literal reads as a string
        CTokenType.Comment => style.Comment,
        CTokenType.Number => style.Number,
        _ => Colors.Black,
    };
}