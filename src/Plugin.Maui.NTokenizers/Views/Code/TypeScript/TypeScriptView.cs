using System.Text;
using Microsoft.Maui.Graphics;
using NTokenizers.Typescript;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Standalone TypeScript source view: renders one TypeScript source on the shared rendering
/// core — no frame, no header — with the tokenizer's four semantic roles colored (keyword,
/// string, comment, number); everything else stays neutral. Renders from
/// <see cref="CodeStyles.TypeScript"/>; the same mapping powers fenced ```typescript blocks in
/// <see cref="MarkdownView"/>.
/// </summary>
public sealed class TypeScriptView : CodeViewBase
{
    /// <summary>
    /// Parses the source with the TypeScript tokenizer and writes the monospace runs to
    /// this view's writer, colored from the registry style (read per token, so a restyle
    /// reaches the tokens that follow).
    /// </summary>
    protected override Task RunParseAsync(Stream stream, Encoding encoding, CancellationToken cancellationToken) =>
        TypescriptTokenizer.Create().ParseAsync(stream, encoding, cancellationToken, token =>
        {
            Emit(token, CodeStyles.TypeScript, _queue);
            return Task.CompletedTask;
        });

    /// <summary>
    /// Writes a fenced ```typescript block's tokens — the fenced-code recipe's dispatch arm
    /// calls this: the same role mapping and monospace runs as the standalone view.
    /// </summary>
    internal static Task WriteFencedAsync(TypeScriptCodeBlockMetadata metadata, TypeScriptStyle style, ISharedCoreWriter writer) =>
        metadata.ParseInlinesAsync(token =>
        {
            Emit(token, style, writer);
            return Task.CompletedTask;
        });

    private static void Emit(TypescriptToken token, TypeScriptStyle style, ISharedCoreWriter writer)
    {
        if (string.IsNullOrEmpty(token.Value))
        {
            return;
        }

        writer.Write(token.Value, FontStyleType.Normal, FontWeights.Normal, ColorFor(token.TokenType, style), monospace: true, preformatted: true);
    }

    /// <summary>
    /// Maps the TypeScript tokenizer's token types to the four semantic roles; identifiers,
    /// operators and punctuation stay neutral — color carries meaning, grammar gets none.
    /// </summary>
    internal static Color ColorFor(TypescriptTokenType tokenType, TypeScriptStyle style) => tokenType switch
    {
        TypescriptTokenType.Keyword => style.Keyword,
        TypescriptTokenType.StringValue => style.StringValue,
        TypescriptTokenType.Comment => style.Comment,
        TypescriptTokenType.Number => style.Number,
        _ => Colors.Black,
    };
}