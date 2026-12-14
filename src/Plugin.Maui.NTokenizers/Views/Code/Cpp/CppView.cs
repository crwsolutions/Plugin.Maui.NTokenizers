using System.Text;
using Microsoft.Maui.Graphics;
using NTokenizers.Cpp;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Standalone C++ source view: renders one C++ source on the shared rendering
/// core — no frame, no header — with the tokenizer's four semantic roles colored (keyword,
/// string, comment, number); everything else stays neutral. Renders from
/// <see cref="CodeStyles.Cpp"/>; the same mapping powers fenced ```cpp blocks in
/// <see cref="MarkdownView"/>.
/// </summary>
public sealed class CppView : CodeViewBase
{
    /// <summary>
    /// Parses the source with the C++ tokenizer and writes the monospace runs to
    /// this view's writer, colored from the registry style (read per token, so a restyle
    /// reaches the tokens that follow).
    /// </summary>
    protected override Task RunParseAsync(Stream stream, Encoding encoding, CancellationToken cancellationToken) =>
        CppTokenizer.Create().ParseAsync(stream, encoding, cancellationToken, token =>
        {
            Emit(token, CodeStyles.Cpp, _queue);
            return Task.CompletedTask;
        });

    /// <summary>
    /// Writes a fenced ```cpp block's tokens — the fenced-code recipe's dispatch arm
    /// calls this: the same role mapping and monospace runs as the standalone view.
    /// </summary>
    internal static Task WriteFencedAsync(CppCodeBlockMetadata metadata, CppStyle style, ISharedCoreWriter writer) =>
        metadata.ParseInlinesAsync(token =>
        {
            Emit(token, style, writer);
            return Task.CompletedTask;
        });

    private static void Emit(CppToken token, CppStyle style, ISharedCoreWriter writer)
    {
        if (string.IsNullOrEmpty(token.Value))
        {
            return;
        }

        writer.Write(token.Value, FontStyleType.Normal, FontWeights.Normal, ColorFor(token.TokenType, style), monospace: true, preformatted: true);
    }

    /// <summary>
    /// Maps the C++ tokenizer's token types to the four semantic roles; identifiers,
    /// operators and punctuation stay neutral — color carries meaning, grammar gets none.
    /// </summary>
    internal static Color ColorFor(CppTokenType tokenType, CppStyle style) => tokenType switch
    {
        CppTokenType.Keyword or CppTokenType.Boolean or CppTokenType.Null => style.Keyword, // the literals read as keywords
        CppTokenType.StringValue or CppTokenType.CharValue => style.StringValue, // a character literal reads as a string
        CppTokenType.Comment => style.Comment,
        CppTokenType.Number => style.Number,
        _ => Colors.Black,
    };
}