using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

/// <summary>
/// The custom-handler image demo: the page injects a resolver that serves the
/// app's own picture for every URL — the handler wins over the download toggle,
/// which stays off on this page.
/// </summary>
public sealed partial class ImagesHandlerViewModel : ObservableObject
{
    [ObservableProperty]
    public partial string? MarkdownText { get; set; }

    /// <summary>The block image alignment (Left/Center/Right inside the frame's content box).</summary>
    [ObservableProperty]
    public partial MarkdownImageAlignment ImageAlignment { get; set; }

    /// <summary>Loads the handler sample document.</summary>
    public void Load()
    {
        MarkdownText = """
            # Images: custom handler

            An injected resolver serves the app's own picture (dotnet_bot.png) for
            every URL — the handler wins over the download toggle, which stays off.
            A null resolution degrades silently to the placeholder.

            Inline `=40x40`: ![tiny](https://example.com/anything =40x40) rides the line.

            `=120x120` and `=240x120`:

            ![bot square](https://example.com/square =120x120)

            ![bot wide](https://example.com/wide =240x120)

            One-sided `=x80` follows the aspect: ![bot tall](https://example.com/tall =x80)

            The null-resolved URL keeps the placeholder: ![null](https://example.com/null-me)

            > Quotes and lists go through the handler too: ![quoted](https://example.com/quoted =40x40)
            """;
    }
}