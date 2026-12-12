#if ANDROID
using Android.Graphics;
using AndroidPaint = Android.Graphics.Paint;
using MauiColor = Microsoft.Maui.Graphics.Color;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;

namespace Plugin.Maui.NTokenizers.Internal;

internal static class AndroidMonospaceText
{
    private static readonly object s_paintLock = new();
    private static readonly Dictionary<(float Size, int Weight, FontStyleType Style), AndroidPaint> s_paints = [];

    public static float Measure(string text, float size, int weight, FontStyleType style, float scale)
    {
        var physicalScale = scale > 0 ? scale : 1;
        lock (s_paintLock)
        {
            return GetPaint(size * physicalScale, weight, style).MeasureText(text) / physicalScale;
        }
    }

    public static bool TryDraw(ICanvas canvas, string text, float x, float y, float size, int weight, FontStyleType style, MauiColor color)
    {
        var nativeCanvas = GetNativeCanvas(canvas, out var scale);
        if (nativeCanvas is null)
        {
            return false;
        }

        lock (s_paintLock)
        {
            var paint = GetPaint(size * scale, weight, style);
            paint.Color = new Android.Graphics.Color(
                ToColorChannel(color.Red),
                ToColorChannel(color.Green),
                ToColorChannel(color.Blue),
                ToColorChannel(color.Alpha));
            nativeCanvas.DrawText(text, x * scale, y * scale - paint.GetFontMetrics().Top, paint);
        }

        return true;
    }

    private static AndroidPaint GetPaint(float size, int weight, FontStyleType style)
    {
        var key = (size, weight, style);
        if (s_paints.TryGetValue(key, out var paint))
        {
            return paint;
        }

        var isBold = weight >= FontWeights.Bold;
        var isItalic = style != FontStyleType.Normal;
        var typefaceStyle = (isBold, isItalic) switch
        {
            (true, true) => TypefaceStyle.BoldItalic,
            (true, false) => TypefaceStyle.Bold,
            (false, true) => TypefaceStyle.Italic,
            _ => TypefaceStyle.Normal,
        };

        paint = new AndroidPaint(PaintFlags.AntiAlias)
        {
            TextSize = size,
        };
        paint.SetTypeface(Typeface.Create(Typeface.Monospace, typefaceStyle));
        s_paints.Add(key, paint);
        return paint;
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

    private static int ToColorChannel(float channel) => Math.Clamp((int)(channel * 255), 0, 255);
}
#endif
