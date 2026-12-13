using Microsoft.Maui.Graphics;
using NTokenizers.C;
using NTokenizers.Cpp;
using NTokenizers.CSharp;
using NTokenizers.Core;
using NTokenizers.Css;
using NTokenizers.Go;
using NTokenizers.Html;
using NTokenizers.Java;
using NTokenizers.Json;
using NTokenizers.Kotlin;
using NTokenizers.Markdown;
using NTokenizers.Python;
using NTokenizers.Rust;
using NTokenizers.Sql;
using NTokenizers.Swift;
using NTokenizers.Toml;
using NTokenizers.Typescript;
using NTokenizers.Xml;
using NTokenizers.Yaml;

namespace Plugin.Maui.NTokenizers.Internal.SharedCore.Blocks;

/// <summary>
/// The fenced code block recipe (block-recipe architecture — one file per heavy block
/// family): the ```lang fence arrives as a <c>CodeBlock</c> token whose metadata decide
/// the path — a known language streams that language's typed token classes (the
/// language view's <c>WriteFencedAsync</c> maps the four semantic roles to colors and
/// writes the monospace runs), an unknown/empty language streams plain
/// <see cref="MarkdownToken"/> text through the preformatted child (the indented-code
/// path, unchanged).
///
/// <para>
/// Around the content the recipe stamps the block's chrome: a pending block separation
/// (the renderer synthesizes it — the separator whitespace the stream carries after the
/// fence is ignored, the box rule; deterministic, console model) and the
/// <c>WriteCodeHeader</c> strip above the band (the language label and the copy button;
/// emitted <b>before</b> the band frame so the band's box starts at the first content
/// line). The band itself is the indented-code frame declaration — same gray background,
/// same inset, no bar.
/// </para>
/// </summary>
internal static class CodeBlock
{
    /// <summary>
    /// The code band's content inset (points): from the band's left edge and right
    /// edge, and above the frame's first line (the header strip's clearance — the
    /// strip paints after the bands and would otherwise cover the band's top
    /// extension, leaving the code flush against the strip). Shared with the
    /// indented-code band so both paths align.
    /// </summary>
    private const float Padding = 6f;

    /// <summary>
    /// Writes the fenced code block: the header strip, the band frame, the optional
    /// language chip and the language-colored content, in that order on the op stream.
    /// </summary>
    internal static async Task WriteAsync(SharedCoreContext context, MarkdownToken token)
    {
        var metadata = token.Metadata;
        if (metadata is null)
        {
            return;
        }

        // The strip's label: the fence's language as written — the raw string
        // (```PY stays 'PY', ```js stays 'js'). Every code block metadata implements
        // ICodeBlockMetadata, so an unknown language carries its raw string too and
        // an empty fence carries none (empty label = the strip shows only the icon).
        var label = (metadata as ICodeBlockMetadata)?.Language ?? string.Empty;

        // The renderer synthesizes the separation (the fence's line ending arrives in
        // the stream as separator whitespace, which the box layout ignores): the block
        // sets it itself, like indented code (deterministic, console model). The blank
        // lines are emitted at the parent — outside the frame — so the band covers
        // exactly the code's lines.
        context.RequestBlockSeparation();

        // The header strip goes on before the band frame is pushed, so the band's box
        // starts at the first content line (the code).
        context.Writer.WriteCodeHeader(label);

        var child = context.CreateChild(DeclareFrame(context.Style));

        // The dispatch (console: WireFencedCode) — each arm is one line into the
        // language's shared fenced write; the typed fence streams the language's token
        // classes, so the sub-parse happens inside the language view.
        switch (metadata)
        {
            case CCodeBlockMetadata m: await CView.WriteFencedAsync(m, CodeStyles.C, context.Writer); break;
            case CppCodeBlockMetadata m: await CppView.WriteFencedAsync(m, CodeStyles.Cpp, context.Writer); break;
            case CSharpCodeBlockMetadata m: await CSharpView.WriteFencedAsync(m, CodeStyles.CSharp, context.Writer); break;
            case CssCodeBlockMetadata m: await CssView.WriteFencedAsync(m, CodeStyles.Css, context.Writer); break;
            case GoCodeBlockMetadata m: await GoView.WriteFencedAsync(m, CodeStyles.Go, context.Writer); break;
            case HtmlCodeBlockMetadata m: await HtmlView.WriteFencedAsync(m, CodeStyles.Html, context.Writer); break;
            case JavaCodeBlockMetadata m: await JavaView.WriteFencedAsync(m, CodeStyles.Java, context.Writer); break;
            case JsonCodeBlockMetadata m: await JsonView.WriteFencedAsync(m, CodeStyles.Json, context.Writer); break;
            case KotlinCodeBlockMetadata m: await KotlinView.WriteFencedAsync(m, CodeStyles.Kotlin, context.Writer); break;
            case PythonCodeBlockMetadata m: await PythonView.WriteFencedAsync(m, CodeStyles.Python, context.Writer); break;
            case RustCodeBlockMetadata m: await RustView.WriteFencedAsync(m, CodeStyles.Rust, context.Writer); break;
            case SqlCodeBlockMetadata m: await SqlView.WriteFencedAsync(m, CodeStyles.Sql, context.Writer); break;
            case SwiftCodeBlockMetadata m: await SwiftView.WriteFencedAsync(m, CodeStyles.Swift, context.Writer); break;
            case TomlCodeBlockMetadata m: await TomlView.WriteFencedAsync(m, CodeStyles.Toml, context.Writer); break;
            case TypeScriptCodeBlockMetadata m: await TypeScriptView.WriteFencedAsync(m, CodeStyles.TypeScript, context.Writer); break;
            case XmlCodeBlockMetadata m: await XmlView.WriteFencedAsync(m, CodeStyles.Xml, context.Writer); break;
            case YamlCodeBlockMetadata m: await YamlView.WriteFencedAsync(m, CodeStyles.Yaml, context.Writer); break;
            default:
                // Unknown/empty language: the generic metadata streams plain Text
                // tokens — the indented-code path, the preformatted child preserves
                // the code's leading spaces and renders monospace.
                child.InitializePreformatted();
                if (metadata is InlineMetadata<MarkdownToken> generic)
                {
                    await generic.ParseInlinesAsync(child.WriteTokenAsync);
                }
                break;
        }

        child.Commit();
    }

    /// <summary>
    /// The frame the fenced block declares — the indented-code band (the style's code
    /// background, the accent falls back to it so the box has no edge bar) with the
    /// content inset by <see cref="Padding"/> — plus the first line's top padding, the
    /// clearance between the header strip and the first code line. No bar level: the
    /// band is the decoration. The frame is a pan group: the code does not wrap (one
    /// source line one laid-out line) and an over-wide block pans horizontally —
    /// the band and the strip stay viewport-width (chrome, not content).
    /// <see cref="MarkdownStyle.WrapCode"/> reinterprets the frame's wide content as
    /// wrapped at prose granularity — the frame (band, inset, strip) is chrome either
    /// way.
    /// </summary>
    private static FrameSpec DeclareFrame(MarkdownStyle style) => new(
        Width: Padding,
        ContributesBarLevel: false,
        BandBackground: style.CodeBlockBackground,
        FirstLineTopPadding: Padding,
        RightInset: Padding,
        IsPanGroup: true);
}