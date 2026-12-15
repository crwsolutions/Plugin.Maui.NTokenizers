namespace Plugin.Maui.NTokenizers.Tests.Harness;

/// <summary>
/// Locates the repo and the golden folders from the test assembly's output directory:
/// walk up to the <c>Plugin.Maui.NTokenizers.slnx</c> the test project lives under.
/// Deterministic locally; regeneration writes the source files, the gate reads them.
/// </summary>
internal static class GoldenPaths
{
    public static string RepoRoot { get; } = FindRepoRoot();

    public static string InputsDir => Path.Combine(TestProjectDir, "Golden", "inputs");

    public static string ExpectedDir => Path.Combine(TestProjectDir, "Golden", "expected");

    private static string TestProjectDir => Path.Combine(RepoRoot, "tests", "Plugin.Maui.NTokenizers.Tests");

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Plugin.Maui.NTokenizers.slnx")))
            {
                return dir.FullName;
            }
            dir = dir.Parent!;
        }
        throw new DirectoryNotFoundException("Plugin.Maui.NTokenizers.slnx not found above " + AppContext.BaseDirectory);
    }
}