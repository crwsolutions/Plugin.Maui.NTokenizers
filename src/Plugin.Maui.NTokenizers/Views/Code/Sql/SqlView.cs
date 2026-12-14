using System.Text;
using Microsoft.Maui.Graphics;
using NTokenizers.Sql;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Standalone SQL source view: renders one SQL source on the shared rendering
/// core — no frame, no header — with the tokenizer's four semantic roles colored (keyword,
/// string, comment, number); everything else stays neutral. Renders from
/// <see cref="CodeStyles.Sql"/>; the same mapping powers fenced ```sql blocks in
/// <see cref="MarkdownView"/>.
/// </summary>
public sealed class SqlView : CodeViewBase
{
    /// <summary>
    /// Parses the source with the SQL tokenizer and writes the monospace runs to
    /// this view's writer, colored from the registry style (read per token, so a restyle
    /// reaches the tokens that follow).
    /// </summary>
    protected override Task RunParseAsync(Stream stream, Encoding encoding, CancellationToken cancellationToken) =>
        SqlTokenizer.Create().ParseAsync(stream, encoding, cancellationToken, token =>
        {
            Emit(token, CodeStyles.Sql, _queue);
            return Task.CompletedTask;
        });

    /// <summary>
    /// Writes a fenced ```sql block's tokens — the fenced-code recipe's dispatch arm
    /// calls this: the same role mapping and monospace runs as the standalone view.
    /// </summary>
    internal static Task WriteFencedAsync(SqlCodeBlockMetadata metadata, SqlStyle style, ISharedCoreWriter writer) =>
        metadata.ParseInlinesAsync(token =>
        {
            Emit(token, style, writer);
            return Task.CompletedTask;
        });

    private static void Emit(SqlToken token, SqlStyle style, ISharedCoreWriter writer)
    {
        if (string.IsNullOrEmpty(token.Value))
        {
            return;
        }

        writer.Write(token.Value, FontStyleType.Normal, FontWeights.Normal, ColorFor(token.TokenType, style), monospace: true, preformatted: true);
    }

    /// <summary>
    /// Maps the SQL tokenizer's token types to the four semantic roles; identifiers,
    /// operators and punctuation stay neutral — color carries meaning, grammar gets none.
    /// </summary>
    internal static Color ColorFor(SqlTokenType tokenType, SqlStyle style) => tokenType switch
    {
        SqlTokenType.Keyword => style.Keyword,
        SqlTokenType.StringValue => style.StringValue,
        SqlTokenType.Comment => style.Comment,
        SqlTokenType.Number => style.Number,
        _ => Colors.Black,
    };
}