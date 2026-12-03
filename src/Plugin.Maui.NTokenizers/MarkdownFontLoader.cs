using Plugin.Maui.NTokenizers.Internal;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Preloads app fonts for the <see cref="MarkdownGraphicsView"/> on Windows.
/// </summary>
/// <remarks>
/// DirectWrite caches its system font collection on the first text layout; a font
/// resolves only when it is already in the process font table at that moment. Call
/// <see cref="PreloadFonts"/> at app startup — after the <c>MauiApp</c> is built and
/// before the first canvas draw — with the same aliases the app registers through
/// <c>ConfigureFonts</c>. After that, the views resolve those fonts to their true
/// DirectWrite family names with no further file access.
/// <para />
/// Off Windows this is a no-op: those platforms keep their own font resolution for
/// the canvas.
/// </remarks>
public static class MarkdownFontLoader
{
    /// <summary>
    /// Registers the given font aliases (the <c>ConfigureFonts</c> names) in the
    /// Windows process font table and caches their DirectWrite family names.
    /// </summary>
    /// <param name="fonts">
    /// The app's font registrar —
    /// <c>mauiApp.Services.GetRequiredService&lt;IFontRegistrar&gt;()</c>.
    /// </param>
    /// <param name="fontNames">The font aliases registered through <c>ConfigureFonts</c>.</param>
    public static void PreloadFonts(IFontRegistrar fonts, params string[] fontNames)
    {
        ArgumentNullException.ThrowIfNull(fonts);

        foreach (var name in fontNames)
        {
            WindowsFontLoader.Resolve(fonts.GetFont(name), name);
        }
    }
}
