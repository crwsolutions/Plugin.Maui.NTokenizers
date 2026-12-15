using Plugin.Maui.NTokenizers.Tests.Harness;

namespace Plugin.Maui.NTokenizers.Tests;

/// <summary>
/// Batch B — the marker gutter & lists (AGENTS.md layout invariants): the gutter is a
/// fixed cell (the widest two-digit number cell plus a gap), so bullet and markers
/// within the cell share the column; a wider marker (100+) shifts by design; a nested list
/// continues its parent item (no blank line); sibling lists keep the blank-line
/// separation. The golden <c>lists.md</c> pins the shapes (including the 22) overflow
/// and the 3. list continuation the tokenizer produces).
/// </summary>
public class ListTests
{
    [Fact]
    public async Task BulletAndTwoDigitMarkerShareTheColumn()
    {
        var bullet = await MarkdownPipeline.RunAsync("- a\n");
        var numbered = await MarkdownPipeline.RunAsync("9. b\n");

        Assert.Equal(bullet[0].ContentX, numbered[0].ContentX);
        Assert.Equal(24f, bullet[0].ContentX); // fixed cell 12 + gap 12 (fake measure).
    }

    [Fact]
    public async Task ThreeDigitMarkerShiftsBeyondTheCell()
    {
        var small = await MarkdownPipeline.RunAsync("- a\n");
        var large = await MarkdownPipeline.RunAsync("100. c\n");

        // The cell is a minimum, not a clip: 100+ shifts the content by its overflow.
        Assert.True(large[0].ContentX > small[0].ContentX);
    }

    [Fact]
    public async Task NestedListContinuesItsParentItem()
    {
        var lines = await MarkdownPipeline.RunAsync("- outer\n  - nested\n- after\n");

        Assert.Equal(3, lines.Count);
        // No blank line between the item and its nested list (the continuation).
        Assert.Equal("outer", SeparationTests.FirstWord(lines[0]));
        Assert.Equal("nested", SeparationTests.FirstWord(lines[1]));
        Assert.Equal("after", SeparationTests.FirstWord(lines[2]));
        // The nested item sits one gutter deeper, marker inside the parent's gutter.
        Assert.True(lines[1].ContentX > lines[0].ContentX);
        Assert.Equal(lines[0].ContentX, lines[1].Markers[0].X);
    }

    [Fact]
    public async Task SiblingListsKeepTheBlankLineSeparation()
    {
        // A marker-type change starts a sibling list: the uniform blank line separates.
        var lines = await MarkdownPipeline.RunAsync("1. first\n\n- second\n");

        Assert.Equal(3, lines.Count);
        Assert.True(SeparationTests.IsBlank(lines[1]));
    }
}