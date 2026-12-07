using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

public sealed partial class StylingViewModel : ObservableObject
{
    [ObservableProperty]
    public partial string? MarkdownText { get; set; }

    /// <summary>Loads the example document as text (no streaming).</summary>
    public void Load()
    {
        MarkdownText = StreamingSimulator.ExampleText;
    }
}
