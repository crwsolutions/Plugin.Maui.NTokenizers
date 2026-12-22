using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

/// <summary>
/// The auto-load image demo: the HTTP fetch mode on, no resolver — every image
/// renders as the placeholder until its bitmap lands.
/// </summary>
public sealed partial class ImagesAutoViewModel : ObservableObject
{
    [ObservableProperty]
    public partial string? MarkdownText { get; set; }

    /// <summary>The block image alignment (Left/Center/Right inside the frame's content box).</summary>
    [ObservableProperty]
    public partial MarkdownImageAlignment ImageAlignment { get; set; }

    /// <summary>The demo's fixed mode: the download toggle is on for this page.</summary>
    public bool DownloadImages => true;

    /// <summary>Loads the auto-load sample document.</summary>
    public void Load()
    {
        MarkdownText = """
            # Images: auto load

            Every image is fetched over plain HTTP(S) — a **placeholder** (icon + label)
            stands until the bitmap lands, then the view replays at its display size.

            A block image without hints fits the width, never upscales — this 150px
            icon shows at its native 150:

            ![VS Code icon](https://raw.githubusercontent.com/microsoft/vscode/main/resources/win32/code_150x150.png)

            Size hints are respected — a `=60x60` contain-fits inline, a `=240x80` box
            fixes the block: ![sized inline](https://avatars.githubusercontent.com/u/9919?v=4 =60x60) and

            ![sized block](https://raw.githubusercontent.com/microsoft/vscode/main/resources/linux/code.png =240x80)

            One-sided hints fix that side and follow the aspect: ![tall](https://avatars.githubusercontent.com/u/9919?v=4 =x80)

            > Quoted images fetch like any other: ![quoted](https://raw.githubusercontent.com/microsoft/vscode/main/resources/linux/code.png =40x40)

            | Table cells never fetch |
            |---|
            | ![cell](https://raw.githubusercontent.com/microsoft/vscode/main/resources/linux/code.png =24x24) stays the placeholder |

            A URL that fails keeps its placeholder — silently: ![missing](https://raw.githubusercontent.com/microsoft/vscode/main/resources/linux/does-not-exist.png =40x40)
            """;
    }
}