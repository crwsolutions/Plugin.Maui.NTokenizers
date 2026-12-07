using Plugin.Maui.NTokenizers.ShowCase.ViewModels;

namespace Plugin.Maui.NTokenizers.ShowCase.Pages;

public partial class CSharpPage : ContentPage
{
    public CSharpPage(CSharpPageViewModel viewModel)
    {
        BindingContext = viewModel;
        InitializeComponent();
    }

    protected override void OnNavigatedTo(NavigatedToEventArgs args)
    {
        base.OnNavigatedTo(args);

        if (BindingContext is CSharpPageViewModel vm)
        {
            vm.Load();
        }
    }
}
