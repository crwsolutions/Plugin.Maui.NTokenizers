namespace Plugin.Maui.NTokenizers.Internal;

using SharedCoreDecoration = Plugin.Maui.NTokenizers.Internal.SharedCore.SharedCoreDecoration;

/// <summary>
/// One laid-out line. <see cref="Y"/> is the distance from the top of the document;
/// <see cref="BlockquoteDepth"/> carries the blockquote bar decoration for this line.
/// </summary>
internal sealed class LayoutLine
{
    /// <summary>Y position in content coordinates (top of the line).</summary>
    public float Y { get; init; }

    /// <summary>Height of the line including its trailing spacing, in points.</summary>
    public float Height { get; set; }

    /// <summary>Text content of this line.</summary>
    public List<TextSegment> Segments { get; } = new();

    /// <summary>Blockquote nesting depth (0 = no blockquote) for the bar decoration.</summary>
    public int BlockquoteDepth { get; init; }

    /// <summary>Content X offset (indent from blockquote bars).</summary>
    public float ContentX { get; init; }

    /// <summary>
    /// Whether this line is a horizontal rule: the renderer paints one hairline across the
    /// available width, centered in the line box, instead of text.
    /// </summary>
    public bool IsRule { get; set; }
}

/// <summary>A run of text with a specific style on a layout line.</summary>
internal sealed class TextSegment
{
    /// <summary>The text to draw.</summary>
    public string Text = "";

    /// <summary>X offset from the start of the line.</summary>
    public float X;

    /// <summary>Width of this segment in points.</summary>
    public float Width;

    /// <summary>Font style type (normal or italic).</summary>
    public Microsoft.Maui.Graphics.FontStyleType FontStyle;

    /// <summary>Font weight (e.g. <see cref="Microsoft.Maui.Graphics.FontWeights.Normal"/> or <see cref="Microsoft.Maui.Graphics.FontWeights.Bold"/>).</summary>
    public int Weight;

    /// <summary>Text color.</summary>
    public Microsoft.Maui.Graphics.Color Color = Microsoft.Maui.Graphics.Colors.Black;

    /// <summary>Whether this run uses the monospace font family (inline code).</summary>
    public bool Monospace;

    /// <summary>Paint decoration of this run (strike, sub/sup shift, mark band).</summary>
    public SharedCoreDecoration Decoration;
}
