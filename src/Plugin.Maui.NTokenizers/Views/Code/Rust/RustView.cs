using System.Text;
using Microsoft.Maui.Graphics;
using NTokenizers.Rust;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Standalone Rust source view: renders one Rust source on the shared rendering
/// core — no frame, no header — with the tokenizer's four semantic roles colored (keyword,
/// string, comment, number); everything else stays neutral. Renders from
/// <see cref="CodeStyles.Rust"/>; the same mapping powers fenced ```rust blocks in
/// <see cref="MarkdownView"/>.
/// </summary>
public sealed class RustView : CodeViewBase
{
    /// <summary>
    /// Parses the source with the Rust tokenizer and writes the monospace runs to
    /// this view's writer, colored from the registry style (read per token, so a restyle
    /// reaches the tokens that follow).
    /// </summary>
    protected override Task RunParseAsync(Stream stream, Encoding encoding, CancellationToken cancellationToken) =>
        RustTokenizer.Create().ParseAsync(stream, encoding, cancellationToken, token =>
        {
            Emit(token, CodeStyles.Rust, _queue);
            return Task.CompletedTask;
        });

    /// <summary>
    /// Writes a fenced ```rust block's tokens — the fenced-code recipe's dispatch arm
    /// calls this: the same role mapping and monospace runs as the standalone view.
    /// </summary>
    internal static Task WriteFencedAsync(RustCodeBlockMetadata metadata, RustStyle style, ISharedCoreWriter writer) =>
        metadata.ParseInlinesAsync(token =>
        {
            Emit(token, style, writer);
            return Task.CompletedTask;
        });

    private static void Emit(RustToken token, RustStyle style, ISharedCoreWriter writer)
    {
        if (string.IsNullOrEmpty(token.Value))
        {
            return;
        }

        writer.Write(token.Value, FontStyleType.Normal, FontWeights.Normal, ColorFor(token.TokenType, style), monospace: true, preformatted: true);
    }

    /// <summary>
    /// Maps the Rust tokenizer's token types to the four semantic roles; identifiers,
    /// operators and punctuation stay neutral — color carries meaning, grammar gets none.
    /// </summary>
    internal static Color ColorFor(RustTokenType tokenType, RustStyle style) => tokenType switch
    {
        RustTokenType.Keyword or RustTokenType.Boolean => style.Keyword, // the literals read as keywords
        RustTokenType.StringValue or RustTokenType.CharValue => style.StringValue, // a character literal reads as a string
        RustTokenType.Comment => style.Comment,
        RustTokenType.Number => style.Number,
        _ => Colors.Black,
    };
}