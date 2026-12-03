namespace Plugin.Maui.NTokenizers.ShowCase;

public partial class MainPage : ContentPage
{
    public MainPage(MainViewModel viewModel)
    {
        BindingContext = viewModel;
        InitializeComponent();
        viewModel.RestartCommand.Execute(null);
    }
}
