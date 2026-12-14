using System.Text;
using Microsoft.Maui.Graphics;
using NTokenizers.Css;
using NTokenizers.Html;
using NTokenizers.Typescript;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Standalone HTML source view: renders one HTML document with the HTML tokenizer's
/// coloring — element names as keywords, attribute values as strings, comments in the
/// comment color; the rest stays neutral. Renders from <see cref="CodeStyles.Html"/>;
/// the same mapping powers fenced ```html blocks in <see cref="MarkdownView"/>.
///
/// <para>
/// HTML is the one language with nested sub-parses: a <c>&lt;style&gt;</c> /
/// <c>&lt;script&gt;</c> element arrives as a container token (empty value) whose
/// metadata are the CSS / TypeScript code metadata — the sub-parse is mandatory
/// (skipping it desyncs the shared reader) and its content renders with the nested
/// language's own mapping and registry style (<see cref="CodeStyles.Css"/> /
/// <see cref="CodeStyles.TypeScript"/>), exactly like a ```css / ```ts fence. The
/// standalone parse and the fenced write share one token dispatcher.
/// </para>
/// </summary>
public sealed class HtmlView : CodeViewBase
{
    /// <summary>
    /// Parses the source with the HTML tokenizer and writes the monospace runs to this
    /// view's writer through the shared token dispatcher (which drives the nested
    /// style/script sub-parses).
    /// </summary>
    protected override Task RunParseAsync(Stream stream, Encoding encoding, CancellationToken cancellationToken) =>
        HtmlTokenizer.Create().ParseAsync(stream, encoding, cancellationToken, token =>
            WriteTokenAsync(token, CodeStyles.Html, _queue));

    /// <summary>
    /// Writes a fenced ```html block's tokens — the fenced-code recipe's dispatch arm
    /// calls this: the same mapping and nested handling as the standalone view.
    /// </summary>
    internal static Task WriteFencedAsync(HtmlCodeBlockMetadata metadata, HtmlStyle style, ISharedCoreWriter writer) =>
        metadata.ParseInlinesAsync(token => WriteTokenAsync(token, style, writer));

    /// <summary>
    /// The one token dispatcher both hosts share: on a nested CSS / TypeScript container
    /// token the sub-parse is driven here (the container token itself emits no run); every
    /// other token is an HTML run.
    /// </summary>
    private static Task WriteTokenAsync(HtmlToken token, HtmlStyle style, ISharedCoreWriter writer) =>
        token.Metadata switch
        {
            CssCodeBlockMetadata cssMeta => CssView.WriteFencedAsync(cssMeta, CodeStyles.Css, writer),
            TypeScriptCodeBlockMetadata tsMeta => TypeScriptView.WriteFencedAsync(tsMeta, CodeStyles.TypeScript, writer),
            _ => Emit(token, style, writer),
        };

    private static Task Emit(HtmlToken token, HtmlStyle style, ISharedCoreWriter writer)
    {
        if (!string.IsNullOrEmpty(token.Value))
        {
            writer.Write(token.Value, FontStyleType.Normal, FontWeights.Normal, ColorFor(token.TokenType, style), monospace: true, preformatted: true);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Maps the HTML tokenizer's token types to the semantic roles; brackets, attribute
    /// names and text stay neutral — color carries meaning, grammar gets none. (HTML has
    /// no numeric literals, so the number role never fires here.)
    /// </summary>
    internal static Color ColorFor(HtmlTokenType tokenType, HtmlStyle style) => tokenType switch
    {
        HtmlTokenType.ElementName => style.Keyword,
        HtmlTokenType.AttributeValue => style.StringValue,
        HtmlTokenType.Comment => style.Comment,
        _ => Colors.Black,
    };
}