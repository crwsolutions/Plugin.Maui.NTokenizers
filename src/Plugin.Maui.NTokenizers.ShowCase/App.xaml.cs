namespace Plugin.Maui.NTokenizers.ShowCase;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var viewModel = MauiProgram.Resolve<MainViewModel>() ?? new MainViewModel();
        return new AppWindow(new MainPage(viewModel));
    }
}
