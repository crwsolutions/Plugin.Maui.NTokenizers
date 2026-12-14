using System.Text;
using Microsoft.Maui.Graphics;
using NTokenizers.Yaml;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Standalone YAML source view: renders one YAML source on the shared rendering
/// core — no frame, no header — with the tokenizer's four semantic roles colored (keyword,
/// string, comment, number); everything else stays neutral. Renders from
/// <see cref="CodeStyles.Yaml"/>; the same mapping powers fenced ```yaml blocks in
/// <see cref="MarkdownView"/>.
/// </summary>
public sealed class YamlView : CodeViewBase
{
    /// <summary>
    /// Parses the source with the YAML tokenizer and writes the monospace runs to
    /// this view's writer, colored from the registry style (read per token, so a restyle
    /// reaches the tokens that follow).
    /// </summary>
    protected override Task RunParseAsync(Stream stream, Encoding encoding, CancellationToken cancellationToken) =>
        YamlTokenizer.Create().ParseAsync(stream, encoding, cancellationToken, token =>
        {
            Emit(token, CodeStyles.Yaml, _queue);
            return Task.CompletedTask;
        });

    /// <summary>
    /// Writes a fenced ```yaml block's tokens — the fenced-code recipe's dispatch arm
    /// calls this: the same role mapping and monospace runs as the standalone view.
    /// </summary>
    internal static Task WriteFencedAsync(YamlCodeBlockMetadata metadata, YamlStyle style, ISharedCoreWriter writer) =>
        metadata.ParseInlinesAsync(token =>
        {
            Emit(token, style, writer);
            return Task.CompletedTask;
        });

    private static void Emit(YamlToken token, YamlStyle style, ISharedCoreWriter writer)
    {
        if (string.IsNullOrEmpty(token.Value))
        {
            return;
        }

        writer.Write(token.Value, FontStyleType.Normal, FontWeights.Normal, ColorFor(token.TokenType, style), monospace: true, preformatted: true);
    }

    /// <summary>
    /// Maps the YAML tokenizer's token types to the four semantic roles; identifiers,
    /// operators and punctuation stay neutral — color carries meaning, grammar gets none.
    /// </summary>
    internal static Color ColorFor(YamlTokenType tokenType, YamlStyle style) => tokenType switch
    {
        YamlTokenType.Key => style.Keyword, // a key heads a mapping and reads as a name
        YamlTokenType.String => style.StringValue,
        YamlTokenType.Comment => style.Comment,
        _ => Colors.Black,
    };
}