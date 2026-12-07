using Plugin.Maui.NTokenizers.ShowCase.ViewModels;

namespace Plugin.Maui.NTokenizers.ShowCase.Pages;

public partial class TypeScriptPage : ContentPage
{
    public TypeScriptPage(TypeScriptPageViewModel viewModel)
    {
        BindingContext = viewModel;
        InitializeComponent();
    }

    protected override void OnNavigatedTo(NavigatedToEventArgs args)
    {
        base.OnNavigatedTo(args);

        if (BindingContext is TypeScriptPageViewModel vm)
        {
            vm.Load();
        }
    }
}
