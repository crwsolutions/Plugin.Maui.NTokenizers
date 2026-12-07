using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

public sealed partial class YamlPageViewModel : ObservableObject
{
    /// <summary>The sample source rendered by the page's <c>YamlView</c>.</summary>
    [ObservableProperty]
    public partial string? Source { get; set; }

    /// <summary>Assigns the sample source shown by the page.</summary>
    public void Load()
    {
        Source = Sample;
    }

    private const string Sample = """
        # Mappings, sequences and anchors.
        defaults: &defaults
          adapter: postgres
          pool: 5
          timeout: 5000

        development:
          <<: *defaults
          database: showcase_dev

        production:
          <<: *defaults
          database: showcase_prod
          hosts:
            - db-1.example.com
            - db-2.example.com

        features:
          - name: highlight
            enabled: true
          - name: tables
            enabled: false
        """;
}