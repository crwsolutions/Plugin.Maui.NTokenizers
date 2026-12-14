using System.Text;
using Microsoft.Maui.Graphics;
using NTokenizers.Python;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Standalone Python source view: renders one Python source on the shared rendering
/// core — no frame, no header — with the tokenizer's four semantic roles colored (keyword,
/// string, comment, number); everything else stays neutral. Renders from
/// <see cref="CodeStyles.Python"/>; the same mapping powers fenced ```python blocks in
/// <see cref="MarkdownView"/>.
/// </summary>
public sealed class PythonView : CodeViewBase
{
    /// <summary>
    /// Parses the source with the Python tokenizer and writes the monospace runs to
    /// this view's writer, colored from the registry style (read per token, so a restyle
    /// reaches the tokens that follow).
    /// </summary>
    protected override Task RunParseAsync(Stream stream, Encoding encoding, CancellationToken cancellationToken) =>
        PythonTokenizer.Create().ParseAsync(stream, encoding, cancellationToken, token =>
        {
            Emit(token, CodeStyles.Python, _queue);
            return Task.CompletedTask;
        });

    /// <summary>
    /// Writes a fenced ```python block's tokens — the fenced-code recipe's dispatch arm
    /// calls this: the same role mapping and monospace runs as the standalone view.
    /// </summary>
    internal static Task WriteFencedAsync(PythonCodeBlockMetadata metadata, PythonStyle style, ISharedCoreWriter writer) =>
        metadata.ParseInlinesAsync(token =>
        {
            Emit(token, style, writer);
            return Task.CompletedTask;
        });

    private static void Emit(PythonToken token, PythonStyle style, ISharedCoreWriter writer)
    {
        if (string.IsNullOrEmpty(token.Value))
        {
            return;
        }

        writer.Write(token.Value, FontStyleType.Normal, FontWeights.Normal, ColorFor(token.TokenType, style), monospace: true, preformatted: true);
    }

    /// <summary>
    /// Maps the Python tokenizer's token types to the four semantic roles; identifiers,
    /// operators and punctuation stay neutral — color carries meaning, grammar gets none.
    /// </summary>
    internal static Color ColorFor(PythonTokenType tokenType, PythonStyle style) => tokenType switch
    {
        PythonTokenType.Keyword => style.Keyword,
        PythonTokenType.StringValue => style.StringValue,
        PythonTokenType.Comment => style.Comment,
        PythonTokenType.Number => style.Number,
        _ => Colors.Black,
    };
}