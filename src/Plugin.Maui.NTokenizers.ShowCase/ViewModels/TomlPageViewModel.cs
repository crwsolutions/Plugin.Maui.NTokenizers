using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

public sealed partial class TomlPageViewModel : ObservableObject
{
    /// <summary>The sample source rendered by the page's <c>TomlView</c>.</summary>
    [ObservableProperty]
    public partial string? Source { get; set; }

    /// <summary>Assigns the sample source shown by the page.</summary>
    public void Load()
    {
        Source = Sample;
    }

    private const string Sample = """
        # Tables, arrays and multi-line strings.
        title = "NTokenizers ShowCase"
        version = "1.0.0"
        published = true

        [package]
        name = "showcase"
        authors = ["Colin"]

        [dependencies]
        ntokenizers = "10.0.0"

        [[features]]
        id = "highlight"
        enabled = true
        roles = ["keyword", "string", "comment", "number"]

        [server]
        host = "localhost"
        ports = [8080, 8443]
        """;
}