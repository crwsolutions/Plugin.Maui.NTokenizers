using IImage = Microsoft.Maui.Graphics.IImage;

namespace Plugin.Maui.NTokenizers.Tests.Harness;

/// <summary>
/// The deterministic fake bitmap: fixed extents, nothing to decode. The sizing
/// rules compare extents only — the sink never touches the pixels.
/// </summary>
internal sealed class FakeImage(float width, float height) : IImage
{
    public float Width { get; } = width;

    public float Height { get; } = height;

    // The interface's drawing and lifetime members: the tests never paint, never dispose.
    public void Draw(Microsoft.Maui.Graphics.ICanvas canvas, Microsoft.Maui.Graphics.RectF rect)
    {
    }

    public void Dispose()
    {
    }

    // The interface's rescale/save members: the fake never rescales, saves or bridges.
    public IImage Downsize(float size, bool preserveProportion) => this;

    public IImage Downsize(float width, float height, bool preserveProportion) => this;

    public IImage Resize(float width, float height, Microsoft.Maui.Graphics.ResizeMode mode, bool preserveProportion) => this;

    public void Save(Stream stream, Microsoft.Maui.Graphics.ImageFormat format, float quality)
    {
    }

    public Task SaveAsync(Stream stream, Microsoft.Maui.Graphics.ImageFormat format, float quality) => Task.CompletedTask;

    public IImage ToPlatformImage() => this;
}