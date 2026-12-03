using Microsoft.Maui.Controls;
using Plugin.Maui.NTokenizers.ShowCase.Pages;
using Plugin.Maui.NTokenizers.ShowCase.ViewModels;

namespace Plugin.Maui.NTokenizers.ShowCase;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        return IPlatformApplication.Current!.Services.GetService<AppWindow>()
            ?? throw new InvalidOperationException("AppWindow not found in services");
    }
}
