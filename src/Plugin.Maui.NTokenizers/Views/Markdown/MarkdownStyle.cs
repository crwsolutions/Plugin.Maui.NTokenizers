using Microsoft.Maui.Graphics;
using NTokenizers.Markdown;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Typographic style for the <see cref="MarkdownView"/> POC: fixed light colors,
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
        LinkColor = Color.FromRgb(0x09, 0x69, 0xDA); // Link text color (GitHub's link blue; the console uses terminal Blue).
        FootnoteRuleWidth = 250;           // Max width of the short rule above a footnote definition (points).
        FootnoteRuleThickness = 1.5;       // Thickness of that rule (points) — thinner than the blockquote bar.
        CodeBlockBackground = Color.FromRgb(0xF6, 0xF8, 0xFA); // Light gray behind code blocks (GitHub's code tint).
        CodeBlockHeaderBackground = Color.FromRgb(0xEA, 0xEE, 0xF2); // Header strip above fenced code blocks, a step darker than the band.
        WrapCode = false; // Wide pre content pans (the default); true wraps it at prose granularity instead.
        ImageAlignment = MarkdownImageAlignment.Left; // Block images align flush with the content edge (the default).
        TableBorderColor = Color.FromRgb(0xDF, 0xE2, 0xE5);     // The table grid's 1px border (NTokenizers ToHtml's table CSS).
        TableHeaderBackground = Color.FromRgb(0xF6, 0xF8, 0xFA); // Background of the header row (ToHtml's th).
        TableZebraBackground = Color.FromRgb(0xF6, 0xF8, 0xFA); // Background of the zebra body rows (ToHtml's tr:nth-child(even)).
        TableCellPaddingX = 13;                                   // Horizontal cell padding (points; ToHtml's td/th padding).
        TableCellPaddingY = 6;                                    // Vertical cell padding (points).

        // The custom-container palettes (model decision beyond the console, which has no
        // container handling): the built-in set mirrors the NTokenizers ToHtml callout
        // palette (the GitHub light colors), so both renderers agree per name.
        CustomContainerPalettes = new Dictionary<string, CustomContainerPalette>(StringComparer.OrdinalIgnoreCase)
        {
            ["note"] = new(Color.FromRgb(0x09, 0x69, 0xDA), Color.FromRgb(0xDD, 0xF4, 0xFF)),
            ["info"] = new(Color.FromRgb(0x09, 0x69, 0xDA), Color.FromRgb(0xDD, 0xF4, 0xFF)),
            ["tip"] = new(Color.FromRgb(0x1A, 0x7F, 0x3D), Color.FromRgb(0xDA, 0xFB, 0xE1)),
            ["hint"] = new(Color.FromRgb(0x1A, 0x7F, 0x3D), Color.FromRgb(0xDA, 0xFB, 0xE1)),
            ["important"] = new(Color.FromRgb(0x82, 0x50, 0xDF), Color.FromRgb(0xFB, 0xEF, 0xFF)),
            ["warning"] = new(Color.FromRgb(0x9A, 0x67, 0x00), Color.FromRgb(0xFF, 0xF8, 0xC5)),
            ["caution"] = new(Color.FromRgb(0x9A, 0x67, 0x00), Color.FromRgb(0xFF, 0xF8, 0xC5)),
            ["danger"] = new(Color.FromRgb(0xCF, 0x22, 0x2E), Color.FromRgb(0xFF, 0xEB, 0xE9)),
            ["error"] = new(Color.FromRgb(0xCF, 0x22, 0x2E), Color.FromRgb(0xFF, 0xEB, 0xE9)),
        };
        DefaultCustomContainerPalette = new(Color.FromRgb(0xD0, 0xD7, 0xDE), Color.FromRgb(0xF6, 0xF8, 0xFA));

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
            // Links: the label renders in the link color; the renderer paints the
            // underline (console: MarkdownStyles.Link is Blue + Underline — the
            // terminal blue becomes the GitHub link blue, readable on white).
            [MarkdownTokenType.Link] = (FontStyleType.Normal, FontWeights.Normal, LinkColor),
            // Inline raw HTML: the verbatim tag span, a monospace run in a muted orange
            // accent — raw markup reads as markup, not prose.
            [MarkdownTokenType.HtmlTag] = (FontStyleType.Normal, FontWeights.Normal, Colors.Chocolate),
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

    /// <summary>Default text color. The body-family tokens (Text, Bold, BoldItalic)
    /// resolve through this property, so an app can restyle the body text (e.g. white on a
    /// colored chat bubble) by setting it before the content renders.</summary>
    public Color Foreground { get; set; }

    /// <summary>Italic text color. The Italic token resolves through this property,
    /// like <see cref="Foreground"/> does for the body-family tokens.</summary>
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

    /// <summary>Color of link text (<c>[text](url)</c> and autolinks); the renderer
    /// paints an underline under link runs. The console reference styles links terminal
    /// Blue; this GitHub link blue keeps the link readable on the white light theme
    /// (model decision — see AGENTS.md).</summary>
    public Color LinkColor { get; set; }

    /// <summary>Maximum width (points) of the short rule painted above a footnote
    /// definition — the GitHub-style footnote separator, capped so it reads as a marker
    /// of the definition rather than a full-width rule. The rule never exceeds the
    /// available width. Model decision — see AGENTS.md.</summary>
    public double FootnoteRuleWidth { get; set; }

    /// <summary>Thickness (points) of the short rule above a footnote definition —
    /// thinner than the blockquote bar and the full-width horizontal rules, so the
    /// separator reads as a quiet marker. Model decision — see AGENTS.md.</summary>
    public double FootnoteRuleThickness { get; set; }

    /// <summary>Background color painted behind code blocks — a light gray (GitHub's code
    /// tint, #F6F8FA by default), so the code reads as a distinct region. Indented code
    /// blocks paint it today; fenced code blocks join when they enter the core.
    /// Model decision — see AGENTS.md.</summary>
    public Color CodeBlockBackground { get; set; }

    /// <summary>Background color of the header strip painted above a fenced code block —
    /// a step darker than <see cref="CodeBlockBackground"/> (#EAEEF2 by default), so the
    /// two-tone strip and the code band read as one unit. The strip hosts the copy
    /// button. Model decision — see AGENTS.md.</summary>
    public Color CodeBlockHeaderBackground { get; set; }

    /// <summary>
    /// Whether wide block-level pre content (fenced/indented code, the standalone code
    /// views) wraps instead of panning. False (the default): one source line is one
    /// laid-out line at its intrinsic width and an over-wide block pans horizontally —
    /// the console's terminal-reflow contract, completed by the canvas. True: the sink
    /// wraps the content at prose granularity — word wrap, and a word wider than the
    /// line breaks mid-word at the wrap boundary — with continuation lines flush at
    /// the block's content edge. The band, the inset and the header strip are chrome
    /// either way; tables are unaffected (their shrink-toward-floor rule and
    /// floor-overflow pan are their own). Model decision — see AGENTS.md.
    /// </summary>
    public bool WrapCode { get; set; }

    /// <summary>
    /// The horizontal alignment of a block image — an image standing alone on its
    /// line (the line's only content besides whitespace), inside the frame's content
    /// box (<c>ContentX</c> to the available right edge). Left (the default): flush
    /// with the content edge. Single-line alignment only — no float semantics (no
    /// text flows beside a block image); inline images never align. Applies to
    /// resolved bitmaps only — the placeholder keeps the flow position. Model
    /// decision — see AGENTS.md.
    /// </summary>
    public MarkdownImageAlignment ImageAlignment { get; set; }

    /// <summary>Color of the table's 1px grid — the outer rect and the column/row
    /// separators (border-collapse: one shared line between neighbours). #DFE2E5 by
    /// default, the NTokenizers ToHtml table border. The 1px width is a renderer
    /// constant. Model decision — see AGENTS.md.</summary>
    public Color TableBorderColor { get; set; }

    /// <summary>Background color of a table's header row (the first row) — #F6F8FA by
    /// default, the ToHtml <c>th</c> tint. The header additionally renders bold. Model
    /// decision — see AGENTS.md.</summary>
    public Color TableHeaderBackground { get; set; }

    /// <summary>Background color of the zebra table body rows (every second body row,
    /// ToHtml's <c>tr:nth-child(even)</c>) — #F6F8FA by default. Model decision — see
    /// AGENTS.md.</summary>
    public Color TableZebraBackground { get; set; }

    /// <summary>Horizontal padding inside a table cell, in points (13 by default — the
    /// ToHtml <c>td/th</c> padding). It counts toward every column's natural width. Model
    /// decision — see AGENTS.md.</summary>
    public double TableCellPaddingX { get; set; }

    /// <summary>Vertical padding inside a table cell, in points (6 by default — the
    /// ToHtml <c>td/th</c> padding). Model decision — see AGENTS.md.</summary>
    public double TableCellPaddingY { get; set; }

    /// <summary>
    /// The palettes the custom containers (<c>::: name</c>) paint with, keyed by the
    /// container name — the lookup is case-insensitive. The built-in set mirrors the
    /// NTokenizers ToHtml callout palette (the GitHub light colors): note/info, tip/hint,
    /// important, warning/caution and danger/error. Apps can add or replace entries
    /// before the document renders.
    /// </summary>
    public IDictionary<string, CustomContainerPalette> CustomContainerPalettes { get; }

    /// <summary>
    /// The palette a container name the <see cref="CustomContainerPalettes"/> dictionary
    /// does not know renders with — a neutral gray box, so an unknown container still
    /// reads as one. Model decision — see AGENTS.md.
    /// </summary>
    public CustomContainerPalette DefaultCustomContainerPalette { get; set; }

    /// <summary>
    /// Resolves the palette a custom container renders with: the entry for its name,
    /// else the default palette.
    /// </summary>
    internal CustomContainerPalette ResolveContainerPalette(string name) =>
        CustomContainerPalettes.TryGetValue(name, out var palette) ? palette : DefaultCustomContainerPalette;

    /// <summary>Returns the inline style for a token type; unknown types fall back to plain text.</summary>
    public (FontStyleType Style, int Weight, Color Color) GetStyle(MarkdownTokenType type)
    {
        if (!inlineStyles.TryGetValue(type, out var spec))
        {
            spec = inlineStyles[MarkdownTokenType.Text];
        }
        // The settable color properties are the live source for the body-family tokens —
        // the constructor's colors are only their defaults, so the properties were dead
        // until they resolved here. Defaults render identically.
        return type switch
        {
            MarkdownTokenType.Italic => (spec.Style, spec.Weight, ItalicColor),
            MarkdownTokenType.Text or MarkdownTokenType.Bold or MarkdownTokenType.BoldItalic
                => (spec.Style, spec.Weight, Foreground),
            _ => spec,
        };
    }

    /// <summary>
    /// Returns the paint decoration for a token type (strike, sub/sup shift, mark band);
    /// types without one return <see cref="SharedCoreDecoration.None"/>.
    /// </summary>
    internal SharedCoreDecoration GetDecoration(MarkdownTokenType type) =>
        inlineDecorations.TryGetValue(type, out var decoration) ? decoration : SharedCoreDecoration.None;
}
