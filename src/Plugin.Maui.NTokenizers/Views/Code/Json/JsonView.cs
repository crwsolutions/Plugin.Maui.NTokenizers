using System.Text;
using Microsoft.Maui.Graphics;
using NTokenizers.Json;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Standalone JSON source view: renders one JSON source on the shared rendering
/// core — no frame, no header — with the tokenizer's four semantic roles colored (keyword,
/// string, comment, number); everything else stays neutral. Renders from
/// <see cref="CodeStyles.Json"/>; the same mapping powers fenced ```json blocks in
/// <see cref="MarkdownView"/>.
/// </summary>
public sealed class JsonView : CodeViewBase
{
    /// <summary>
    /// Parses the source with the JSON tokenizer and writes the monospace runs to
    /// this view's writer, colored from the registry style (read per token, so a restyle
    /// reaches the tokens that follow).
    /// </summary>
    protected override Task RunParseAsync(Stream stream, Encoding encoding, CancellationToken cancellationToken) =>
        JsonTokenizer.Create().ParseAsync(stream, encoding, cancellationToken, token =>
        {
            Emit(token, CodeStyles.Json, _queue);
            return Task.CompletedTask;
        });

    /// <summary>
    /// Writes a fenced ```json block's tokens — the fenced-code recipe's dispatch arm
    /// calls this: the same role mapping and monospace runs as the standalone view.
    /// </summary>
    internal static Task WriteFencedAsync(JsonCodeBlockMetadata metadata, JsonStyle style, ISharedCoreWriter writer) =>
        metadata.ParseInlinesAsync(token =>
        {
            Emit(token, style, writer);
            return Task.CompletedTask;
        });

    private static void Emit(JsonToken token, JsonStyle style, ISharedCoreWriter writer)
    {
        if (string.IsNullOrEmpty(token.Value))
        {
            return;
        }

        writer.Write(token.Value, FontStyleType.Normal, FontWeights.Normal, ColorFor(token.TokenType, style), monospace: true, preformatted: true);
    }

    /// <summary>
    /// Maps the JSON tokenizer's token types to the four semantic roles; identifiers,
    /// operators and punctuation stay neutral — color carries meaning, grammar gets none.
    /// </summary>
    internal static Color ColorFor(JsonTokenType tokenType, JsonStyle style) => tokenType switch
    {
        JsonTokenType.True or JsonTokenType.False or JsonTokenType.Null => style.Keyword, // the literals read as keywords; property names stay neutral
        JsonTokenType.StringValue => style.StringValue,
        JsonTokenType.Number => style.Number,
        _ => Colors.Black,
    };
}