using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

public sealed partial class StylingViewModel : ObservableObject
{
    private bool _loaded;

    /// <summary>Whether the document was already loaded (prevents a double load on re-navigation).</summary>
    public bool IsLoaded => _loaded;

    [ObservableProperty]
    public partial string? MarkdownText { get; set; }

    /// <summary>
    /// Loads the example document as text (no streaming) on first navigation;
    /// subsequent navigations are a no-op.
    /// </summary>
    public Task LoadAsync()
    {
        if (!_loaded)
        {
            _loaded = true;
            MarkdownText = StreamingSimulator.ExampleText;
        }

        return Task.CompletedTask;
    }
}
