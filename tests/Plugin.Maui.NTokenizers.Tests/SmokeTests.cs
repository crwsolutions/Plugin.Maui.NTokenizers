using Plugin.Maui.NTokenizers.Internal.SharedCore;

namespace Plugin.Maui.NTokenizers.Tests;

/// <summary>
/// Scaffolding smoke test: the test project restores, builds and runs against the
/// library reference (proving the net11.0 TFM resolves and the stack is wired), and
/// the library's internals are visible to the test assembly.
/// </summary>
public class SmokeTests
{
    [Fact]
    public void TestProjectIsWired()
    {
        Assert.Equal(2 + 2, 4);
    }

    [Fact]
    public void InternalSinkIsConstructible()
    {
        // InternalsVisibleTo proof: the internal sink constructs with a fake measure
        // and a default style; a fresh sink carries no content.
        var sink = new SharedCoreSink(new MarkdownStyle(), (_, _, _, _) => 0f);
        Assert.Empty(sink.Lines);
        Assert.Equal(0f, sink.ContentHeight);
    }
}