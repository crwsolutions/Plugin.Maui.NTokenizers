using Plugin.Maui.NTokenizers.Internal;
using Plugin.Maui.NTokenizers.Tests.Harness;

namespace Plugin.Maui.NTokenizers.Tests;

// The internal layout model — aliased: Microsoft.Maui.Graphics (globally imported via the
// MAUI packages) has its own LayoutLine/TextSegment types.
using LayoutLine = Plugin.Maui.NTokenizers.Internal.LayoutLine;

/// <summary>
/// Batch G — the copy collector: <see cref="CodeTextCollector.Collect"/> output equals
/// the fence's source verbatim in both pan and WrapCode modes (a wrap continuation
/// joins without a newline), and the stamped icon rect sits inside the header line
/// (hit-test facts, coordinates only — the hit-test and the clipboard stay manual).
/// </summary>
public class CopyCollectorTests
{
    private static string FenceDoc => "```csharp\nvar alpha = 1;\nvar beta = " + new string('z', 100) + ";\n```\n";

    private static string ExpectedSource => "var alpha = 1;\nvar beta = " + new string('z', 100) + ";";

    [Fact]
    public async Task PanModeCopyIsTheSourceVerbatim()
    {
        var lines = await MarkdownPipeline.RunAsync(FenceDoc);

        Assert.Equal(ExpectedSource, CodeTextCollector.Collect(lines, HeaderIndex(lines)));
    }

    [Fact]
    public async Task WrapCodeModeCopyIsTheSourceVerbatim()
    {
        var lines = await MarkdownPipeline.RunAsync(FenceDoc, wrapCode: true);

        // The wide line wrapped (continuations stamp), and the collector joins them
        // without newlines — the copy is still the source verbatim.
        Assert.Contains(lines, l => l.IsWrapContinuation);
        Assert.Equal(ExpectedSource, CodeTextCollector.Collect(lines, HeaderIndex(lines)));
    }

    [Fact]
    public async Task IconRectIsInsideTheHeaderLine()
    {
        var lines = await MarkdownPipeline.RunAsync("```\ncode\n```\n");
        var header = lines.First(l => l.CodeHeader is not null).CodeHeader!;

        Assert.InRange(header.IconY, 0f, header.Height);
        Assert.True(header.IconX >= 0f);
        Assert.True(header.IconX + header.IconSize <= MarkdownPipeline.ViewportWidth);
    }

    private static int HeaderIndex(IReadOnlyList<LayoutLine> lines)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].CodeHeader is not null)
            {
                return i;
            }
        }
        Assert.Fail("no code header stamped");
        return -1;
    }
}