using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

public sealed partial class CssPageViewModel : ObservableObject
{
    /// <summary>The sample source rendered by the page's <c>CssView</c>.</summary>
    [ObservableProperty]
    public partial string? Source { get; set; }

    /// <summary>Assigns the sample source shown by the page.</summary>
    public void Load()
    {
        Source = Sample;
    }

    private const string Sample = """
        /* Selectors, custom properties and a media query. */
        :root {
            --accent: #0078d4;
            --radius: 8px;
        }

        .card {
            border-radius: var(--radius);
            padding: 16px 24px;
            background: #ffffff;
            box-shadow: 0 2px 8px rgba(0, 0, 0, 0.12);
        }

        .card:hover {
            color: var(--accent);
        }

        @media (max-width: 600px) {
            .card {
                padding: 8px;
            }
        }
        """;
}