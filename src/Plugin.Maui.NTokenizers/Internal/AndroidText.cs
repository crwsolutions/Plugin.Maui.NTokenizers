#if ANDROID
using Android.Graphics;
using AndroidPaint = Android.Graphics.Paint;
using GFont = Microsoft.Maui.Graphics.Font;
using MauiColor = Microsoft.Maui.Graphics.Color;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;

namespace Plugin.Maui.NTokenizers.Internal;

/// <summary>
/// The native Android text path: draws through the platform canvas with a cached
/// <see cref="AndroidPaint"/>, bypassing the MAUI canvas's per-call text pipeline. The
/// bounding-box <c>DrawString</c> the renderer uses builds a <c>StaticLayout</c> per
/// segment, and the canvas re-resolves the typeface per segment whenever the font object
/// changes — a fresh <see cref="GFont"/> per segment always counts as changed, and a named
/// family then goes through an asset-font load (or a full assets-folder enumeration).
/// Every pan move invalidates the whole full-height view, so a repaint is the whole
/// document and those per-segment costs are what make panning stutter. One cached paint
/// per font spec and one native <c>DrawText</c> per segment keep a repaint cheap.
///
/// <para>
/// Placement: the line-box top is pinned to y via <c>− fontMetrics.Top</c> — the same
/// placement the canvas path's Top alignment produces (the shipped system-monospace path
/// already relied on it), so mixed-font lines stay aligned. Named families resolve through
/// the same <c>IFont.ToTypeface</c> the canvas uses, so an app-registered font resolves
/// exactly as it does on the canvas path; the system monospace family keeps its direct
/// <see cref="Typeface.Monospace"/> typeface.
/// </para>
/// </summary>
internal static class AndroidText
{
    private static readonly object s_lock = new();

    // One paint per font spec. The line-box offset (the ascent, negative) is fixed per
    // paint — read it once instead of allocating a FontMetrics per draw.
    private readonly record struct Entry(AndroidPaint Paint, float Top);

    private static readonly Dictionary<(string Family, float Size, int Weight, FontStyleType Style, bool SystemMonospace), Entry> s_paints = [];

    /// <summary>Measures system-monospace text in DIPs (the canvas measurement's counterpart).</summary>
    public static float Measure(string text, float size, int weight, FontStyleType style, float scale)
    {
        var physicalScale = scale > 0 ? scale : 1;
        lock (s_lock)
        {
            return GetEntry(string.Empty, size * physicalScale, weight, style, true).Paint.MeasureText(text) / physicalScale;
        }
    }

    /// <summary>
    /// The first-line baseline distance (line-box top to baseline) of a font spec, in
    /// DIPs — the same cached metrics the draw path places glyphs with. The paint is
    /// sized in the canvas's native space (<c>size × scale</c>), so its metrics come
    /// back in that space: the draw path places the baseline at <c>y × scale − Top</c>,
    /// i.e. at <c>y − Top / scale</c> in DIPs, and this returns that DIP distance —
    /// the raw <c>− Top</c> would be density-times too large. Callers that position
    /// against the baseline (the renderer's link underlines) derive their Y from this,
    /// so they land on the line the glyphs actually sit on.
    /// </summary>
    public static float GetBaseline(ICanvas canvas, string family, float size, bool systemMonospace, int weight, FontStyleType style)
    {
        GetNativeCanvas(canvas, out var scale);
        lock (s_lock)
        {
            return -GetEntry(family, size * scale, weight, style, systemMonospace).Top / scale;
        }
    }

    /// <summary>
    /// Draws one run natively at its DIP position; false when the canvas exposes no
    /// platform canvas (the caller falls back to the MAUI canvas path).
    /// </summary>
    public static bool TryDraw(ICanvas canvas, string text, float x, float y, float size,
        string family, bool systemMonospace, int weight, FontStyleType style, MauiColor color)
    {
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        var nativeCanvas = GetNativeCanvas(canvas, out var scale);
        if (nativeCanvas is null)
        {
            return false;
        }

        lock (s_lock)
        {
            var entry = GetEntry(family, size * scale, weight, style, systemMonospace);
            entry.Paint.SetARGB(
                ToChannel(color.Alpha),
                ToChannel(color.Red),
                ToChannel(color.Green),
                ToChannel(color.Blue));
            nativeCanvas.DrawText(text, x * scale, y * scale - entry.Top, entry.Paint);
        }

        return true;
    }

    private static Entry GetEntry(string family, float size, int weight, FontStyleType style, bool systemMonospace)
    {
        var key = (family, size, weight, style, systemMonospace);
        if (s_paints.TryGetValue(key, out var entry))
        {
            return entry;
        }

        var typeface = systemMonospace
            ? Typeface.Create(Typeface.Monospace, ResolveStyle(weight, style))
            : new GFont(family, weight, style).ToTypeface() ?? Typeface.Default;

        var paint = new AndroidPaint(PaintFlags.AntiAlias)
        {
            TextSize = size,
        };
        paint.SetTypeface(typeface);

        // The binding annotates GetFontMetrics() as possibly-null — an analysis artifact
        // (it allocates a fresh FontMetrics); the line-box offset is read once per paint.
        var metrics = paint.GetFontMetrics();
        entry = new Entry(paint, metrics?.Top ?? 0f);
        s_paints.Add(key, entry);
        return entry;
    }

    private static TypefaceStyle ResolveStyle(int weight, FontStyleType style)
    {
        var isBold = weight >= FontWeights.Bold;
        var isItalic = style != FontStyleType.Normal;
        return (isBold, isItalic) switch
        {
            (true, true) => TypefaceStyle.BoldItalic,
            (true, false) => TypefaceStyle.Bold,
            (false, true) => TypefaceStyle.Italic,
            _ => TypefaceStyle.Normal,
        };
    }

    private static Android.Graphics.Canvas? GetNativeCanvas(ICanvas canvas, out float scale)
    {
        scale = 1;
        while (canvas is ScalingCanvas scalingCanvas)
        {
            scale *= scalingCanvas.GetScale();
            canvas = scalingCanvas.ParentCanvas;
        }

        return (canvas as PlatformCanvas)?.Canvas;
    }

    private static int ToChannel(float channel) => Math.Clamp((int)(channel * 255), 0, 255);
}
#endif