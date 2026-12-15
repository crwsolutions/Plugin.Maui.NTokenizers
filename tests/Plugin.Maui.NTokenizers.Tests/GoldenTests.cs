using Plugin.Maui.NTokenizers.Tests.Harness;

namespace Plugin.Maui.NTokenizers.Tests;

/// <summary>
/// The golden gate: every <c>Golden/inputs/*.md</c> has a matching
/// <c>Golden/expected/*.dump.txt</c>; each input is run through the real pipeline and
/// its line dump diffed against the expectation. On mismatch the test fails with a
/// unified diff — that diff is the review artifact (a package bump that changes the
/// NTokenizers stream shows up here as a golden diff to review).
///
/// <para>
/// Regeneration: set <c>NTOKENIZERS_REGOLDEN=1</c> and run the tests — the expected
/// files are rewritten from the current output; the next run gates on them.
/// </para>
/// </summary>
public class GoldenTests
{
    /// <summary>
    /// The golden table: (golden name, input file relative to the repo root, WrapCode flag).
    /// The wrapcode variant reuses an input's content via the style flag.
    /// </summary>
    public static TheoryData<string, string, bool> Inputs => new()
    {
        // Batch A — separation contract.
        { "separation", "tests/Plugin.Maui.NTokenizers.Tests/Golden/inputs/separation.md", false },

        // Batch B — marker gutter & lists.
        { "lists", "tests/Plugin.Maui.NTokenizers.Tests/Golden/inputs/lists.md", false },

        // Batch C — wrap & mid-word break.
        { "wrap", "tests/Plugin.Maui.NTokenizers.Tests/Golden/inputs/wrap.md", false },

        // Batch D — pan groups & WrapCode (the wrapcode variant reuses the input).
        { "wide-fence", "tests/Plugin.Maui.NTokenizers.Tests/Golden/inputs/wide-fence.md", false },
        { "wide-fence-wrapcode", "tests/Plugin.Maui.NTokenizers.Tests/Golden/inputs/wide-fence.md", true },

        // Batch F — table streaming (ragged + aligned).
        { "table", "tests/Plugin.Maui.NTokenizers.Tests/Golden/inputs/table.md", false },

        // Batch H — stream-quirk goldens. The quirk checklist (AGENTS.md "Quirks
        // observed in the stream") maps to the inputs below:
        // - typographic replacements ((c)/(r)/(tm)/(p)/+-)      -> quirk-typographic
        // - emoji resolved (:alien:) / unresolved (:avocado:)    -> quirk-emoji
        // - inline code, strike/mark/sub/sup/inserted, html tag -> quirk-inline
        // - nested blockquote + list-in-quote                   -> quirk-quote
        // - custom container (known + unknown name)             -> quirk-container
        // - footnote reference + consecutive defs + in-quote    -> quirk-footnote
        // - fenced csharp (4 roles) + html nested style/script
        //   + unknown language + empty fence                    -> quirk-code
        // - indented code                                       -> quirk-indented
        // - link/autolink/image fallback + unresolved refs      -> quirk-links
        // - heading scales 1-6                                  -> headings
        // - the big combined document                           -> example_text (repo root)
        { "quirk-typographic", "tests/Plugin.Maui.NTokenizers.Tests/Golden/inputs/quirk-typographic.md", false },
        { "quirk-emoji", "tests/Plugin.Maui.NTokenizers.Tests/Golden/inputs/quirk-emoji.md", false },
        { "quirk-inline", "tests/Plugin.Maui.NTokenizers.Tests/Golden/inputs/quirk-inline.md", false },
        { "quirk-quote", "tests/Plugin.Maui.NTokenizers.Tests/Golden/inputs/quirk-quote.md", false },
        { "quirk-container", "tests/Plugin.Maui.NTokenizers.Tests/Golden/inputs/quirk-container.md", false },
        { "quirk-footnote", "tests/Plugin.Maui.NTokenizers.Tests/Golden/inputs/quirk-footnote.md", false },
        { "quirk-code", "tests/Plugin.Maui.NTokenizers.Tests/Golden/inputs/quirk-code.md", false },
        { "quirk-indented", "tests/Plugin.Maui.NTokenizers.Tests/Golden/inputs/quirk-indented.md", false },
        { "quirk-links", "tests/Plugin.Maui.NTokenizers.Tests/Golden/inputs/quirk-links.md", false },
        { "headings", "tests/Plugin.Maui.NTokenizers.Tests/Golden/inputs/headings.md", false },
        { "example-text", "example_text.md", false },
    };

    [Theory]
    [MemberData(nameof(Inputs))]
    public async Task GoldenMatches(string goldenName, string inputPath, bool wrapCode)
    {
        var markdown = await File.ReadAllTextAsync(Path.Combine(GoldenPaths.RepoRoot, inputPath), TestContext.Current.CancellationToken);
        // The dump is normalized to LF: git stores the goldens with LF endings, while
        // the dumper emits the platform newline — the gate must not depend on either.
        var dump = LineDumper.Dump(await MarkdownPipeline.RunAsync(markdown, wrapCode: wrapCode)).Replace("\r\n", "\n");
        var expectedPath = Path.Combine(GoldenPaths.ExpectedDir, goldenName + ".dump.txt");

        if (Environment.GetEnvironmentVariable("NTOKENIZERS_REGOLDEN") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(expectedPath)!);
            await File.WriteAllTextAsync(expectedPath, dump, TestContext.Current.CancellationToken);
            return;
        }

        Assert.True(File.Exists(expectedPath), $"missing golden expectation: {expectedPath} (regenerate with NTOKENIZERS_REGOLDEN=1)");
        var expected = await File.ReadAllTextAsync(expectedPath, TestContext.Current.CancellationToken);
        if (!string.Equals(expected, dump, StringComparison.Ordinal))
        {
            Assert.Fail(UnifiedDiff.Create(expected, dump, goldenName));
        }
    }
}