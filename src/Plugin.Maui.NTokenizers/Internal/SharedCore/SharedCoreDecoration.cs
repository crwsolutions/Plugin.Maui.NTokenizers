namespace Plugin.Maui.NTokenizers.Internal.SharedCore;

/// <summary>
/// The inline decoration a write run carries — the paint concern of the markdown inline
/// tokens that are not plain styled text. It is deliberately NOT
/// <c>Microsoft.Maui.Graphics.Text.TextAttribute</c>: that enum has no members for marked or
/// inserted text, and the renderer's decorations (strike line, highlight band, sub/sup shift)
/// are this control's own model decisions, not platform attributes.
/// </summary>
internal enum SharedCoreDecoration
{
    /// <summary>No decoration (plain styled text).</summary>
    None,

    /// <summary>A strike line through the run (<c>~~strike~~</c>).</summary>
    Strikethrough,

    /// <summary>A subscript run (<c>H~2~O</c>): smaller, shifted below the body baseline.</summary>
    Subscript,

    /// <summary>A superscript run (<c>14^th^</c>): smaller, shifted above the body baseline.</summary>
    Superscript,

    /// <summary>Marked text (<c>==mark==</c>): a highlight band behind the glyphs.</summary>
    MarkedText,

    /// <summary>Inserted text (<c>++ins++</c>): styled by its color only (no paint decoration).</summary>
    InsertedText,
}