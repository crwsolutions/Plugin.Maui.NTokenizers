using Microsoft.Maui.Graphics;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Role colors for the standalone <c>SwiftView</c> and every fenced Swift code
/// block. Defaults come from <see cref="CodePalette.Default"/>; restyle the language app-wide
/// through <see cref="CodeStyles.Swift"/> (set a property, or replace the instance).
/// </summary>
public sealed class SwiftStyle
{
    /// <summary>Color of keywords (the language's reserved words).</summary>
    public Color Keyword { get; set; } = CodePalette.Default.Keyword;

    /// <summary>Color of string literals.</summary>
    public Color StringValue { get; set; } = CodePalette.Default.StringValue;

    /// <summary>Color of comments.</summary>
    public Color Comment { get; set; } = CodePalette.Default.Comment;

    /// <summary>Color of numeric literals.</summary>
    public Color Number { get; set; } = CodePalette.Default.Number;
}