using Plugin.Maui.NTokenizers.ShowCase.ViewModels;

namespace Plugin.Maui.NTokenizers.ShowCase.Pages;

public partial class CSharpStylingPage : ContentPage
{
    public CSharpStylingPage(CSharpStylingViewModel viewModel)
    {
        BindingContext = viewModel;
        InitializeComponent();
    }

    protected override void OnNavigatedTo(NavigatedToEventArgs args)
    {
        base.OnNavigatedTo(args);

        if (BindingContext is CSharpStylingViewModel vm)
        {
            vm.Load();
        }
    }
}
