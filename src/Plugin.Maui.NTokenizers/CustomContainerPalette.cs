using Microsoft.Maui.Graphics;

namespace Plugin.Maui.NTokenizers;

/// <summary>
/// The two colors a custom container (<c>::: name</c>) paints: the accent bar at its
/// left edge and the light background band behind its content.
/// </summary>
/// <param name="Accent">The accent bar color, painted as a straight-edged bar at the band's left edge.</param>
/// <param name="Background">The light background tint painted across the container's full width.</param>
public sealed record CustomContainerPalette(Color Accent, Color Background);