using Plugin.Maui.NTokenizers.Internal;
using Plugin.Maui.NTokenizers.Internal.SharedCore;
using Plugin.Maui.NTokenizers.Tests.Harness;

namespace Plugin.Maui.NTokenizers.Tests;

// The internal layout model — aliased: Microsoft.Maui.Graphics (globally imported via the
// MAUI packages) has its own LayoutLine/TextSegment types.
using LayoutLine = Plugin.Maui.NTokenizers.Internal.LayoutLine;
using TextSegment = Plugin.Maui.NTokenizers.Internal.TextSegment;

/// <summary>
/// The image support: the op's facts (label fallback, '=WxH' sizes), the sink's
/// layout-time branching (disabled = today's fallback pair, byte-identical; miss =
/// the placeholder; hit = the resolved bitmap with the sizing rule), the block
/// image's alignment stamping inside a frame, and the replay determinism of a
/// seeded store. The harness store is seeded — no fetch, no dispatcher (the
/// production orchestration — scan, generation guard — lives in the view).
/// </summary>
public class ImageTests
{
    private const string Url = "https://x.example/i.png";

    /// <summary>A seeded store: enabled (the toggle), the URL cached to a 200×100 bitmap.</summary>
    private static ImageStore SeededStore(float width = 200, float height = 100)
    {
        // The dispatcher is never touched: seeding bypasses the fetch path entirely.
        var store = new ImageStore(null!) { DownloadImages = true };
        store.Seed(Url, new FakeImage(width, height));
        return store;
    }

    private static TextSegment ImageSegment(LayoutLine line) =>
        line.Segments.Single(s => s.ImageUrl is not null);

    [Fact]
    public async Task ImageOpCarriesTheLabelFallbackAndTheSizeHints()
    {
        var ops = await MarkdownPipeline.RecordOpsAsync("![alt](https://x/y.png =120x80 \"T\") ![](https://x/z.png)\n");
        var imageOps = ops.Where(o => o.Op == SharedCoreOp.WriteImage).ToList();

        Assert.Equal(2, imageOps.Count);
        Assert.Equal("alt", imageOps[0].Text);
        Assert.Equal("https://x/y.png", imageOps[0].Href);
        Assert.Equal(120, imageOps[0].ImageWidth);
        Assert.Equal(80, imageOps[0].ImageHeight);
        // No alt, no title: the URL is the label, and no '=WxH' rides.
        Assert.Equal("https://x/z.png", imageOps[1].Text);
        Assert.Null(imageOps[1].ImageWidth);
        Assert.Null(imageOps[1].ImageHeight);
        // One op per image — the fallback pair is the sink's layout-time decision.
        Assert.DoesNotContain(ops, o => o.Op == SharedCoreOp.WriteIcon);
    }

    [Theory]
    [InlineData(null, null, 200f, 100f)]  // none: fit the available width, never upscale.
    [InlineData(120, 80, 120f, 60f)]      // both: contain-fit into the box, aspect preserved.
    [InlineData(100, null, 100f, 50f)]    // width: fixed, the height follows the aspect.
    [InlineData(null, 50, 100f, 50f)]     // height: fixed, the width follows the aspect.
    public async Task ResolvedImageFollowsTheSizingRule(int? width, int? height, float expectedWidth, float expectedHeight)
    {
        var size = (width, height) switch
        {
            (not null, not null) => $" ={width}x{height}",
            (not null, null) => $" ={width}x",
            (null, not null) => $" =x{height}",
            _ => "",
        };
        var lines = await MarkdownPipeline.RunAsync($"![a]({Url}{size})\n", images: SeededStore());
        var line = lines.Single(l => l.Segments.Count > 0);
        var seg = ImageSegment(line);

        Assert.NotNull(seg.Image);
        Assert.Equal(expectedWidth, seg.Width, 3);
        Assert.Equal(expectedHeight, seg.ImageHeight, 3);
        // The line grew to carry the bitmap (the body line height is 18).
        Assert.Equal(MathF.Max(18f, expectedHeight), line.Height, 3);
        // The URL still rides the segment: the click hit-test is unchanged.
        Assert.Equal(Url, seg.Href);
    }

    [Fact]
    public async Task PlaceholderIsOneImageSegmentCarryingTheFallbackFacts()
    {
        // Enabled with a cold store: the miss path — the placeholder.
        var store = new ImageStore(null!) { DownloadImages = true };
        var lines = await MarkdownPipeline.RunAsync("![alt](https://x.example/other.png)\n", images: store);
        var seg = ImageSegment(lines.Single(l => l.Segments.Count > 0));

        Assert.Equal("https://x.example/other.png", seg.ImageUrl);
        Assert.Equal("https://x.example/other.png", seg.Href);
        Assert.Null(seg.Image);
        Assert.Equal(InlineIconKind.Picture, seg.Icon);
        Assert.Equal("alt", seg.Text);
        // The unit's width: the icon's advance (size + one measured space, ×1) plus
        // the label's measured width (FakeMeasure: 6/char).
        Assert.Equal((14f + 6f) + 3 * 6f, seg.Width, 3);
        Assert.True(seg.ImageLabelOffset > 0f);
    }

    [Fact]
    public async Task DisabledStoreRendersTheFallbackPairByteIdentically()
    {
        const string doc = "text ![alt](https://x.example/i.png) tail\n";
        var plain = await MarkdownPipeline.RunAsync(doc);
        var withOffStore = await MarkdownPipeline.RunAsync(doc, images: new ImageStore(null!));

        Assert.Equal(LineDumper.Dump(plain), LineDumper.Dump(withOffStore));
        // And it is the pair: the icon segment plus the label segment.
        var segs = withOffStore.SelectMany(l => l.Segments).ToList();
        Assert.Contains(segs, s => s.Icon == InlineIconKind.Picture && s.Href == Url);
        Assert.Contains(segs, s => s.Text == "alt" && s.Href == Url);
    }

    [Fact]
    public async Task BlockImageAlignsInsideAQuoteFrame()
    {
        var style = new MarkdownStyle { ImageAlignment = MarkdownImageAlignment.Right };
        var lines = await MarkdownPipeline.RunAsync($"> ![a]({Url})\n", style, images: SeededStore());
        var line = lines.Single(l => l.Segments.Count > 0);
        var seg = ImageSegment(line);

        // Right: flush with the content box's right edge (quote prefix = 16+3+8).
        Assert.Equal(MarkdownPipeline.ViewportWidth, line.ContentX + seg.X + seg.Width, 3);
        // The alignment moved it off the content edge.
        Assert.True(seg.X > 0f);
    }

    [Fact]
    public async Task BlockImageCentersInsideAListFrame()
    {
        var style = new MarkdownStyle { ImageAlignment = MarkdownImageAlignment.Center };
        var lines = await MarkdownPipeline.RunAsync($"- ![a]({Url})\n", style, images: SeededStore());
        var line = lines.Single(l => l.Segments.Count > 0);
        var seg = ImageSegment(line);

        var available = MarkdownPipeline.ViewportWidth - line.ContentX;
        Assert.Equal((available - seg.Width) / 2f, seg.X, 3);
    }

    [Fact]
    public async Task InlineImageNeverAligns()
    {
        var style = new MarkdownStyle { ImageAlignment = MarkdownImageAlignment.Right };
        var lines = await MarkdownPipeline.RunAsync($"before ![a]({Url}) after\n", style, images: SeededStore());
        var line = lines.Single(l => l.Segments.Count > 0);
        var seg = ImageSegment(line);

        // The image rides the flow after "before " (FakeMeasure: 7 chars × 6).
        Assert.Equal(7 * 6f, seg.X, 3);
    }

    [Fact]
    public async Task PlaceholderBlockImageDoesNotAlign()
    {
        // The decision table: resolved only — a cold store's placeholder keeps the flow position.
        var style = new MarkdownStyle { ImageAlignment = MarkdownImageAlignment.Right };
        var store = new ImageStore(null!) { DownloadImages = true };
        var lines = await MarkdownPipeline.RunAsync($"> ![a]({Url})\n", style, images: store);
        var line = lines.Single(l => l.Segments.Count > 0);

        Assert.Null(ImageSegment(line).Image);
        Assert.Equal(0f, ImageSegment(line).X, 3);
    }

    [Fact]
    public async Task SeededStoreReplayIsDeterministic()
    {
        var ops = await MarkdownPipeline.RecordOpsAsync($"> ![a]({Url})\n- x ![b]({Url})\n");
        var style = new MarkdownStyle();

        var first = LineDumper.Dump(MarkdownPipeline.Replay(ops, style, MarkdownPipeline.ViewportWidth, SeededStore()));
        var second = LineDumper.Dump(MarkdownPipeline.Replay(ops, style, MarkdownPipeline.ViewportWidth, SeededStore()));

        Assert.Equal(first, second);
    }

    [Fact]
    public async Task ImageInTableCellStaysTheFallbackPair()
    {
        // Cell content rides the region: the image is never fetched, always the pair.
        var doc = "| h |\n| --- |\n| ![alt](" + Url + ") |\n";
        var lines = await MarkdownPipeline.RunAsync(doc, images: SeededStore());
        var region = lines.Single(l => l.Table is not null);
        var cellSegs = region.Table!.Rows.SelectMany(r => r.Cells).SelectMany(c => c.Lines).SelectMany(l => l.Segments).ToList();

        Assert.Contains(cellSegs, s => s.Icon == InlineIconKind.Picture && s.Href == Url);
        Assert.Contains(cellSegs, s => s.Text == "alt" && s.Href == Url);
        Assert.DoesNotContain(cellSegs, s => s.ImageUrl is not null);
    }
}