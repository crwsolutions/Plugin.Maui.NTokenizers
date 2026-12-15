using Plugin.Maui.NTokenizers.Internal;
using Plugin.Maui.NTokenizers.Internal.SharedCore;
using Plugin.Maui.NTokenizers.Tests.Harness;

namespace Plugin.Maui.NTokenizers.Tests;

// The internal layout model — aliased: Microsoft.Maui.Graphics (globally imported via the
// MAUI packages) has its own LayoutLine/TextSegment types.
using LayoutLine = Plugin.Maui.NTokenizers.Internal.LayoutLine;

/// <summary>
/// Batch H companion — the stream facts the golden dump cannot show (its columns are
/// geometry): the typographic replacements, the emoji resolution and fallback, the
/// inline decorations, the monospace runs, the link/image hrefs and the footnote
/// reference notation. The goldens gate the geometry of these shapes; these
/// assertions explain that the right content rides them.
/// </summary>
public class SegmentFactsTests
{
    [Fact]
    public async Task TypographicReplacementsRideTheReplacementCharacter()
    {
        var lines = await MarkdownPipeline.RunAsync("(c) (r) (tm) (p) and +-\n");
        var text = AllText(lines);

        Assert.Contains("©", text);
        Assert.Contains("®", text);
        Assert.Contains("™", text);
        Assert.Contains("§", text);
        Assert.Contains("±", text);
        Assert.DoesNotContain("(c)", text);
    }

    [Fact]
    public async Task EmojiResolvesAndFallsBackToShortcode()
    {
        var lines = await MarkdownPipeline.RunAsync(":alien: :avocado:\n");
        var text = AllText(lines);

        Assert.Contains("👽", text);      // alien resolves in the registry.
        Assert.Contains(":avocado:", text); // avocado does not: the shortcode text stays.
    }

    [Fact]
    public async Task InlineDecorationsStampThePaintDecoration()
    {
        var lines = await MarkdownPipeline.RunAsync("~~struck~~ ==marked== H~2~O x^2^ ++inserted++\n");
        var segments = lines.SelectMany(l => l.Segments).ToList();

        Assert.Contains(segments, s => s.Text == "struck" && s.Decoration == SharedCoreDecoration.Strikethrough);
        Assert.Contains(segments, s => s.Text == "marked" && s.Decoration == SharedCoreDecoration.MarkedText);
        Assert.Contains(segments, s => s.Text == "2" && s.Decoration == SharedCoreDecoration.Subscript);
        Assert.Contains(segments, s => s.Text == "2" && s.Decoration == SharedCoreDecoration.Superscript);
        Assert.Contains(segments, s => s.Text == "inserted");
    }

    [Fact]
    public async Task InlineCodeAndHtmlTagAreMonospaceRuns()
    {
        var lines = await MarkdownPipeline.RunAsync("a `code` b <br />\n");
        var segments = lines.SelectMany(l => l.Segments).ToList();

        Assert.Contains(segments, s => s.Text == "code" && s.Monospace);
        // The tag span arrives split (`<br ` + `/>`): each run is monospace.
        Assert.Contains(segments, s => s.Text == "<br " && s.Monospace);
        Assert.Contains(segments, s => s.Text == "/>" && s.Monospace);
    }

    [Fact]
    public async Task LinksAndAutolinksCarryTheHref()
    {
        var lines = await MarkdownPipeline.RunAsync("[link](https://example.com) <https://autolink.example>\n");
        var segments = lines.SelectMany(l => l.Segments).ToList();

        Assert.Contains(segments, s => s.Text == "link" && s.Href == "https://example.com");
        Assert.Contains(segments, s => s.Text == "https://autolink.example" && s.Href == "https://autolink.example");
    }

    [Fact]
    public async Task ImageRendersAsIconPlusLabelWithTheHref()
    {
        var lines = await MarkdownPipeline.RunAsync("![alt](img.png) ![](img2.png \"Title\")\n");
        var segments = lines.SelectMany(l => l.Segments).ToList();

        Assert.Contains(segments, s => s.Icon == InlineIconKind.Picture && s.Href == "img.png");
        Assert.Contains(segments, s => s.Text == "alt" && s.Href == "img.png");
        // No alt: the title is the label, and the href rides the icon too.
        Assert.Contains(segments, s => s.Icon == InlineIconKind.Picture && s.Href == "img2.png");
        Assert.Contains(segments, s => s.Text == "Title" && s.Href == "img2.png");
    }

    [Fact]
    public async Task UnresolvedReferencesPassThroughVerbatim()
    {
        var lines = await MarkdownPipeline.RunAsync("[text][ref] ![alt][id]\n");
        var text = AllText(lines);

        Assert.Contains("[text][ref]", text);
        Assert.Contains("![alt][id]", text);
    }

    [Fact]
    public async Task FootnoteReferenceRendersAsBracketedSuperscript()
    {
        var lines = await MarkdownPipeline.RunAsync("note[^a]\n\n[^a]: def\n");
        var segments = lines.SelectMany(l => l.Segments).ToList();

        Assert.Contains(segments, s => s.Text == "[a]" && s.Decoration == SharedCoreDecoration.Superscript);
    }

    private static string AllText(IReadOnlyList<LayoutLine> lines) =>
        string.Concat(lines.SelectMany(l => l.Segments.Select(s => s.Text)));
}