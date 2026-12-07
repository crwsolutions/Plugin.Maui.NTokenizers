using Microsoft.Maui.Graphics;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// The four semantic roles a code tokenizer distinguishes and the renderer colors: a
/// keyword, a string, a comment, a number. Identifier, operator and punctuation runs are
/// deliberately uncolored — color carries meaning, grammar gets none (model decision;
/// the console's terminal ANSI palette is the artifact this replaces).
/// </summary>
public sealed record CodePalette(Color Keyword, Color StringValue, Color Comment, Color Number)
{
    /// <summary>
    /// The standard palette every language style defaults from: GitHub/VS light taste on the
    /// light code band — keyword blue, string dark red, comment green, number teal.
    /// </summary>
    public static CodePalette Default { get; } = new(
        Keyword: Color.FromRgb(0x00, 0x00, 0xFF),
        StringValue: Color.FromRgb(0xA3, 0x15, 0x15),
        Comment: Color.FromRgb(0x00, 0x80, 0x00),
        Number: Color.FromRgb(0x09, 0x86, 0x58));
}