using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

/// <summary>
/// The HTML sample carries a &lt;style&gt; and a &lt;script&gt; block on purpose: they
/// arrive as nested sub-parses (CSS and TypeScript tokenizers inside the HTML stream),
/// so this page proves the nested-content coloring works.
/// </summary>
public sealed partial class HtmlPageViewModel : ObservableObject
{
    /// <summary>The sample source rendered by the page's <c>HtmlView</c>.</summary>
    [ObservableProperty]
    public partial string? Source { get; set; }

    /// <summary>Assigns the sample source shown by the page.</summary>
    public void Load()
    {
        Source = Sample;
    }

    private const string Sample = """
        <!DOCTYPE html>
        <html lang="en">
        <head>
          <meta charset="utf-8">
          <title>Nested sub-parse demo</title>
          <style>
            body {
              font-family: sans-serif;
              margin: 0;
              background: #f6f8fa;
            }
            .banner { color: #0078d4; }
          </style>
        </head>
        <body>
          <!-- the comment above stays an HTML comment -->
          <h1 class="banner">Nested languages</h1>
          <p>This paragraph is plain HTML.</p>
          <script>
            const greeting = "from TypeScript";
            function shout(text) {
              return text.toUpperCase() + "!";
            }
            console.log(shout(greeting));
          </script>
        </body>
        </html>
        """;
}