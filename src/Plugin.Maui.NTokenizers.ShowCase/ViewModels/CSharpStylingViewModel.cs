using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

/// <summary>Renders the C# source sample statically (no streaming).</summary>
public sealed partial class CSharpStylingViewModel : ObservableObject
{
    /// <summary>The source rendered by the page's <c>CSharpView</c>.</summary>
    [ObservableProperty]
    public partial string? Source { get; set; }

    /// <summary>Assigns the C# source sample shown by the page.</summary>
    public void Load()
    {
        Source = CSharpSample.Source;
    }
}
