using Microsoft.Maui.Graphics;
using NTokenizers.Markdown;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Typographic style for the <see cref="MarkdownGraphicsView"/> POC: fixed light colors,
/// no dark mode. The token-to-style mapping is table-driven so the final NuGet package can
/// extend it without touching the layout engine.
/// </summary>
public sealed class MarkdownStyle
{
    private readonly Dictionary<MarkdownTokenType, (FontStyleType Style, int Weight, Color Color)> inlineStyles;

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

        inlineStyles = new Dictionary<MarkdownTokenType, (FontStyleType, int, Color)>
        {
            [MarkdownTokenType.Text] = (FontStyleType.Normal, FontWeights.Normal, Colors.Black),
            [MarkdownTokenType.Italic] = (FontStyleType.Italic, FontWeights.Normal, Colors.DimGray),
            [MarkdownTokenType.Bold] = (FontStyleType.Normal, FontWeights.Bold, Colors.Black),
            [MarkdownTokenType.BoldItalic] = (FontStyleType.Italic, FontWeights.Bold, Colors.Black),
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

    /// <summary>Returns the inline style for a token type; unknown types fall back to plain text.</summary>
    public (FontStyleType Style, int Weight, Color Color) GetStyle(MarkdownTokenType type)
    {
        if (!inlineStyles.TryGetValue(type, out var spec))
        {
            spec = inlineStyles[MarkdownTokenType.Text];
        }
        return spec;
    }
}
