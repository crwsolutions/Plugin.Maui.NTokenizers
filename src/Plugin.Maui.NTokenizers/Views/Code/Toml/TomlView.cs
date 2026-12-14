using System.Text;
using Microsoft.Maui.Graphics;
using NTokenizers.Toml;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Standalone TOML source view: renders one TOML source on the shared rendering
/// core — no frame, no header — with the tokenizer's four semantic roles colored (keyword,
/// string, comment, number); everything else stays neutral. Renders from
/// <see cref="CodeStyles.Toml"/>; the same mapping powers fenced ```toml blocks in
/// <see cref="MarkdownView"/>.
/// </summary>
public sealed class TomlView : CodeViewBase
{
    /// <summary>
    /// Parses the source with the TOML tokenizer and writes the monospace runs to
    /// this view's writer, colored from the registry style (read per token, so a restyle
    /// reaches the tokens that follow).
    /// </summary>
    protected override Task RunParseAsync(Stream stream, Encoding encoding, CancellationToken cancellationToken) =>
        TomlTokenizer.Create().ParseAsync(stream, encoding, cancellationToken, token =>
        {
            Emit(token, CodeStyles.Toml, _queue);
            return Task.CompletedTask;
        });

    /// <summary>
    /// Writes a fenced ```toml block's tokens — the fenced-code recipe's dispatch arm
    /// calls this: the same role mapping and monospace runs as the standalone view.
    /// </summary>
    internal static Task WriteFencedAsync(TomlCodeBlockMetadata metadata, TomlStyle style, ISharedCoreWriter writer) =>
        metadata.ParseInlinesAsync(token =>
        {
            Emit(token, style, writer);
            return Task.CompletedTask;
        });

    private static void Emit(TomlToken token, TomlStyle style, ISharedCoreWriter writer)
    {
        if (string.IsNullOrEmpty(token.Value))
        {
            return;
        }

        writer.Write(token.Value, FontStyleType.Normal, FontWeights.Normal, ColorFor(token.TokenType, style), monospace: true, preformatted: true);
    }

    /// <summary>
    /// Maps the TOML tokenizer's token types to the four semantic roles; identifiers,
    /// operators and punctuation stay neutral — color carries meaning, grammar gets none.
    /// </summary>
    internal static Color ColorFor(TomlTokenType tokenType, TomlStyle style) => tokenType switch
    {
        TomlTokenType.Boolean => style.Keyword, // the literals read as keywords
        TomlTokenType.StringValue => style.StringValue,
        TomlTokenType.Comment => style.Comment,
        TomlTokenType.Number => style.Number,
        _ => Colors.Black,
    };
}