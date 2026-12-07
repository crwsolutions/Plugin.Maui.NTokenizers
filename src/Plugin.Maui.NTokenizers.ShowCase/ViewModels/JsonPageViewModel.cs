using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

public sealed partial class JsonPageViewModel : ObservableObject
{
    /// <summary>The sample source rendered by the page's <c>JsonView</c>.</summary>
    [ObservableProperty]
    public partial string? Source { get; set; }

    /// <summary>Assigns the sample source shown by the page.</summary>
    public void Load()
    {
        Source = Sample;
    }

    private const string Sample = """
        {
          "name": "ntokenizers-showcase",
          "version": "1.0.0",
          "published": true,
          "downloads": null,
          "keywords": ["markdown", "streaming", "maui"],
          "maintainers": [
            { "name": "Colin", "role": "author", "active": true }
          ],
          "limits": {
            "maxWidth": 918,
            "fontSize": 14.5,
            "retries": 3
          }
        }
        """;
}