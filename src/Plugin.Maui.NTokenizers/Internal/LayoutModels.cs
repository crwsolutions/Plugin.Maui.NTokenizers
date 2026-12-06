namespace Plugin.Maui.NTokenizers.Internal;

using SharedCoreDecoration = Plugin.Maui.NTokenizers.Internal.SharedCore.SharedCoreDecoration;

/// <summary>
/// One laid-out line. <see cref="Y"/> is the distance from the top of the document;
/// <see cref="BarDepth"/> carries the bar decoration stamped by the active frames.
/// </summary>
internal sealed class LayoutLine
{
    /// <summary>Y position in content coordinates (top of the line).</summary>
    public float Y { get; init; }

    /// <summary>Height of the line including its trailing spacing, in points.</summary>
    public float Height { get; set; }

    /// <summary>
    /// The line's text scale (the composed frame scale — the heading's text-size ratio),
    /// stamped by the sink: the renderer paints the line's runs at TextSize × this scale.
    /// Stamped rather than derived from <see cref="Height"/>, which also carries the line's
    /// bottom margin.
    /// </summary>
    public float Scale { get; init; } = 1f;

    /// <summary>Text content of this line.</summary>
    public List<TextSegment> Segments { get; } = new();

    /// <summary>Bar depth (count of active bar-contributing frames; 0 = no bar) for the bar decoration.</summary>
    public int BarDepth { get; init; }

    /// <summary>Content X offset (the composed prefix width of the active frames).</summary>
    public float ContentX { get; init; }

    /// <summary>
    /// Left-side marker segments stamped onto the line from the active frame markers
    /// (the list markers): drawn left of <see cref="ContentX"/>, inside the composed
    /// prefix, at their stamped X. Empty for frames without a marker.
    /// </summary>
    public List<TextSegment> Markers { get; } = new();

    /// <summary>
    /// Whether this line is a horizontal rule: the renderer paints one hairline across the
    /// available width, centered in the line box, instead of text.
    /// </summary>
    public bool IsRule { get; set; }

    /// <summary>
    /// The capped width of a rule line (the footnote separator), stamped by the sink
    /// against the pass width; 0 (the default) means the rule spans the full available
    /// width and the renderer derives it from the view width.
    /// </summary>
    public float RuleWidth { get; set; }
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
