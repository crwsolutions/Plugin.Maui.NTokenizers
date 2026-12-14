using System.Text;
using Microsoft.Maui.Graphics;
using NTokenizers.CSharp;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Standalone C# source view: renders one C# source on the shared rendering
/// core — no frame, no header — with the tokenizer's four semantic roles colored (keyword,
/// string, comment, number); everything else stays neutral. Renders from
/// <see cref="CodeStyles.CSharp"/>; the same mapping powers fenced ```csharp blocks in
/// <see cref="MarkdownView"/>.
/// </summary>
public sealed class CSharpView : CodeViewBase
{
    /// <summary>
    /// Parses the source with the C# tokenizer and writes the monospace runs to
    /// this view's writer, colored from the registry style (read per token, so a restyle
    /// reaches the tokens that follow).
    /// </summary>
    protected override Task RunParseAsync(Stream stream, Encoding encoding, CancellationToken cancellationToken) =>
        CSharpTokenizer.Create().ParseAsync(stream, encoding, cancellationToken, token =>
        {
            Emit(token, CodeStyles.CSharp, _queue);
            return Task.CompletedTask;
        });

    /// <summary>
    /// Writes a fenced ```csharp block's tokens — the fenced-code recipe's dispatch arm
    /// calls this: the same role mapping and monospace runs as the standalone view.
    /// </summary>
    internal static Task WriteFencedAsync(CSharpCodeBlockMetadata metadata, CSharpStyle style, ISharedCoreWriter writer) =>
        metadata.ParseInlinesAsync(token =>
        {
            Emit(token, style, writer);
            return Task.CompletedTask;
        });

    private static void Emit(CSharpToken token, CSharpStyle style, ISharedCoreWriter writer)
    {
        if (string.IsNullOrEmpty(token.Value))
        {
            return;
        }

        writer.Write(token.Value, FontStyleType.Normal, FontWeights.Normal, ColorFor(token.TokenType, style), monospace: true, preformatted: true);
    }

    /// <summary>
    /// Maps the C# tokenizer's token types to the four semantic roles; identifiers,
    /// operators and punctuation stay neutral — color carries meaning, grammar gets none.
    /// </summary>
    internal static Color ColorFor(CSharpTokenType tokenType, CSharpStyle style) => tokenType switch
    {
        CSharpTokenType.Keyword => style.Keyword,
        CSharpTokenType.StringValue => style.StringValue,
        CSharpTokenType.Comment => style.Comment,
        CSharpTokenType.Number => style.Number,
        _ => Colors.Black,
    };
}