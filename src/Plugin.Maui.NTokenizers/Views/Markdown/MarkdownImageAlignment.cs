namespace Plugin.Maui.NTokenizers;

/// <summary>
/// The horizontal alignment of a block image — an image that stands alone on its
/// line (the line's only content besides whitespace). Single-line alignment only:
/// no float semantics, no text flows beside a block image (accepted limitation).
/// Inline images never align — they wrap like the icon fallback does.
/// </summary>
public enum MarkdownImageAlignment
{
    /// <summary>Flush with the frame's content edge (the default).</summary>
    Left,

    /// <summary>Centered in the frame's content box.</summary>
    Center,

    /// <summary>Flush with the frame's content-box right edge.</summary>
    Right,
}