namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

/// <summary>Streams the C# source sample instead of the default example text.</summary>
public sealed class CSharpStreamingViewModel : StreamingViewModel
{
    public CSharpStreamingViewModel()
        : base(CSharpSample.Source)
    {
    }
}
