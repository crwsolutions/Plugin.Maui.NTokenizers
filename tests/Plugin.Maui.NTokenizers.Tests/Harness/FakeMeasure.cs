using Microsoft.Maui.Graphics;
using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers.Tests.Harness;

/// <summary>
/// The deterministic fake measurement: a fixed width per character — proportional 6,
/// monospace 12 (the ~2× monospace ratio mirrors the real space-advance contract;
/// not realistic glyphs). Style and weight are ignored: the goldens validate the
/// geometry logic (order, separation, stamping), not pixel fidelity against real fonts.
/// </summary>
internal static class FakeMeasure
{
    public const float ProportionalCharWidth = 6f;
    public const float MonospaceCharWidth = 12f;

    public static SharedCoreSink.MeasureWidthFunc MeasureDelegate => Measure;

    public static float Measure(string text, FontStyleType style, int weight, bool monospace) =>
        text.Length * (monospace ? MonospaceCharWidth : ProportionalCharWidth);
}