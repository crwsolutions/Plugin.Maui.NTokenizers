using Microsoft.Maui.Graphics;
using NTokenizers.Markdown;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Typographic style for the <see cref="MarkdownGraphicsView"/> POC: fixed light colors,
/// no dark mode. The token-to-style mapping is table-driven so the final NuGet package can
/// extend it without touching the layout engine.
/// </summary>
public sealed class MarkdownStyle
{
    private readonly Dictionary<MarkdownTokenType, (FontStyleType Style, int Weight, Color Color)> inlineStyles;
    private readonly Dictionary<MarkdownTokenType, SharedCoreDecoration> inlineDecorations;

    public MarkdownStyle()
    {
        TextSize = 14;                    // Font size in points. Line height = TextSize + LineSpacing.
        BlockquoteBarWidth = 3;           // Thickness of the blockquote accent bar.
        BlockquoteIndent = 16;            // Indent added per blockquote nesting level.
        BlockquotePadding = 8;            // Gap between the accent bar and the blockquote text.
        LineSpacing = 4;                  // Space between all lines (including empty ones) — the paragraph rhythm knob.
        Foreground = Colors.Black;        // Default text color.
        ItalicColor = Colors.DimGray;     // Color of italic text.
        BlockquoteBar = Colors.LightGray; // Color of the blockquote accent bar.
        HorizontalRuleColor = Colors.LightGray; // Color of the horizontal rule (console reference: Grey).
        FontFamily = string.Empty;        // Base font family for all text (empty = the system default).
        ScriptScale = 0.7;                // Size ratio of subscript/superscript runs (model decision — the console cannot shift).
        ScriptShiftRatio = 0.35;          // Baseline shift of subscript/superscript runs, as a fraction of TextSize.
        MarkHighlightColor = Color.FromRgb(0xFF, 0xE6, 0x00); // Background band behind marked text (#FFE600).
        Heading1Scale = 1.6;               // Text-size ratio of level-1 headings (console: Level1 renders biggest).
        Heading2To4Scale = 1.35;           // Text-size ratio of level 2-4 headings (console: Level2To4).
        Heading5AndAboveScale = 1.1;       // Text-size ratio of level 5+ headings (console: Level5AndAbove).
        FootnoteColor = Colors.MediumVioletRed; // Footnote reference and definition color (console: Pink1).
        FootnoteRuleWidth = 250;           // Max width of the short rule above a footnote definition (points).
        FootnoteRuleThickness = 1.5;       // Thickness of that rule (points) — thinner than the blockquote bar.

        inlineStyles = new Dictionary<MarkdownTokenType, (FontStyleType, int, Color)>
        {
            [MarkdownTokenType.Text] = (FontStyleType.Normal, FontWeights.Normal, Colors.Black),
            [MarkdownTokenType.Italic] = (FontStyleType.Italic, FontWeights.Normal, Colors.DimGray),
            [MarkdownTokenType.Bold] = (FontStyleType.Normal, FontWeights.Bold, Colors.Black),
            [MarkdownTokenType.BoldItalic] = (FontStyleType.Italic, FontWeights.Bold, Colors.Black),
            // The inline decorations (console: MarkdownStyles.GetStyleForToken). The console's
            // terminal colors do not carry over (Superscript White on a dark background,
            // MarkedText Yellow as a foreground); these are the light-theme equivalents.
            [MarkdownTokenType.Strikethrough] = (FontStyleType.Normal, FontWeights.Normal, Colors.Grey),
            // Typographic replacement (console: MarkdownStyles.TypographicReplacement is Grey).
            [MarkdownTokenType.TypographicReplacement] = (FontStyleType.Normal, FontWeights.Normal, Colors.Grey),
            [MarkdownTokenType.InsertedText] = (FontStyleType.Normal, FontWeights.Normal, Colors.Green),
            [MarkdownTokenType.Subscript] = (FontStyleType.Normal, FontWeights.Normal, Colors.DimGray),
            [MarkdownTokenType.Superscript] = (FontStyleType.Normal, FontWeights.Normal, Colors.DimGray),
            // Emoji (console: MarkdownStyles.Emoji is a terminal Yellow; the light-theme
            // equivalent keeps the warm accent on white).
            [MarkdownTokenType.Emoji] = (FontStyleType.Normal, FontWeights.Normal, Colors.DarkGoldenrod),
            // Footnote reference and definition (console: MarkdownStyles.FootnoteReference /
            // FootnoteDefinition are Pink1; the light-theme equivalent keeps a violet accent).
            [MarkdownTokenType.FootnoteReference] = (FontStyleType.Normal, FontWeights.Normal, FootnoteColor),
            [MarkdownTokenType.FootnoteDefinition] = (FontStyleType.Normal, FontWeights.Normal, FootnoteColor),
        };

        inlineDecorations = new Dictionary<MarkdownTokenType, SharedCoreDecoration>
        {
            [MarkdownTokenType.Strikethrough] = SharedCoreDecoration.Strikethrough,
            [MarkdownTokenType.Subscript] = SharedCoreDecoration.Subscript,
            [MarkdownTokenType.Superscript] = SharedCoreDecoration.Superscript,
            [MarkdownTokenType.MarkedText] = SharedCoreDecoration.MarkedText,
        };
    }

    /// <summary>Body font size in points.</summary>
    public double TextSize { get; set; }

    /// <summary>Width of the blockquote accent bar, in points.</summary>
    public double BlockquoteBarWidth { get; set; }

    /// <summary>Indent added per blockquote nesting level, in points.</summary>
    public double BlockquoteIndent { get; set; }

    /// <summary>Padding between the accent bar and the blockquote text, in points.</summary>
    public double BlockquotePadding { get; set; }

    /// <summary>Space between all lines, in points. Line height = TextSize + LineSpacing; a blank
    /// source line renders as one empty line of that height, which is what separates paragraphs.</summary>
    public double LineSpacing { get; set; }

    /// <summary>Default text color.</summary>
    public Color Foreground { get; set; }

    /// <summary>Italic text color.</summary>
    public Color ItalicColor { get; set; }

    /// <summary>Blockquote accent-bar color.</summary>
    public Color BlockquoteBar { get; set; }

    /// <summary>Horizontal-rule color (the console reference renders the rule in grey).</summary>
    public Color HorizontalRuleColor { get; set; }

    /// <summary>Base font family for all text (a registered font name or a platform family
    /// name); empty (the default) means the system default font. The view's
    /// <c>Font</c> property overrides this when set.</summary>
    public string FontFamily { get; set; }

    /// <summary>Size ratio of subscript/superscript runs relative to <see cref="TextSize"/>.
    /// The console reference cannot shift text (a terminal has no sub/sup), so the shift and
    /// scale are a model decision of this renderer — see AGENTS.md.</summary>
    public double ScriptScale { get; set; }

    /// <summary>Baseline shift of subscript/superscript runs as a fraction of <see cref="TextSize"/>
    /// (subscript moves down, superscript up). Model decision — see AGENTS.md.</summary>
    public double ScriptShiftRatio { get; set; }

    /// <summary>Background band behind marked text (<c>==mark==</c>). The console renders marked
    /// text as a yellow foreground on a terminal; on this light theme the mark is a highlight
    /// band with the default text color (the HTML <c>&lt;mark&gt;</c> semantics).</summary>
    public Color MarkHighlightColor { get; set; }

    /// <summary>Text-size ratio of level-1 headings. The console renders heading levels
    /// bigger than the body text (MarkdownHeadingStyles); a terminal cannot grow the text,
    /// so the ratios are this renderer's model decision — the console's three level classes
    /// (1, 2-4, 5+) are kept.</summary>
    public double Heading1Scale { get; set; }

    /// <summary>Text-size ratio of level 2-4 headings (see <see cref="Heading1Scale"/>).</summary>
    public double Heading2To4Scale { get; set; }

    /// <summary>Text-size ratio of level 5+ headings (see <see cref="Heading1Scale"/>).</summary>
    public double Heading5AndAboveScale { get; set; }

    /// <summary>Color of footnote references (<c>[id]</c>) and footnote definitions.
    /// The console reference styles both Pink1; this violet is the light-theme equivalent
    /// (model decision — see AGENTS.md).</summary>
    public Color FootnoteColor { get; set; }

    /// <summary>Maximum width (points) of the short rule painted above a footnote
    /// definition — the GitHub-style footnote separator, capped so it reads as a marker
    /// of the definition rather than a full-width rule. The rule never exceeds the
    /// available width. Model decision — see AGENTS.md.</summary>
    public double FootnoteRuleWidth { get; set; }

    /// <summary>Thickness (points) of the short rule above a footnote definition —
    /// thinner than the blockquote bar and the full-width horizontal rules, so the
    /// separator reads as a quiet marker. Model decision — see AGENTS.md.</summary>
    public double FootnoteRuleThickness { get; set; }

    /// <summary>Returns the inline style for a token type; unknown types fall back to plain text.</summary>
    public (FontStyleType Style, int Weight, Color Color) GetStyle(MarkdownTokenType type)
    {
        if (!inlineStyles.TryGetValue(type, out var spec))
        {
            spec = inlineStyles[MarkdownTokenType.Text];
        }
        return spec;
    }

    /// <summary>
    /// Returns the paint decoration for a token type (strike, sub/sup shift, mark band);
    /// types without one return <see cref="SharedCoreDecoration.None"/>.
    /// </summary>
    internal SharedCoreDecoration GetDecoration(MarkdownTokenType type) =>
        inlineDecorations.TryGetValue(type, out var decoration) ? decoration : SharedCoreDecoration.None;
}
