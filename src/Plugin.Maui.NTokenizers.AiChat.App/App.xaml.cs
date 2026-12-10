using Microsoft.Extensions.DependencyInjection;

namespace Plugin.Maui.NTokenizers.AiChat.App;

public partial class App : Application
{
	public App()
	{
		InitializeComponent();
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		// The window is a registered service: it owns the page and its initial
		// size/position (the NCockpit pattern).
		return MauiProgram.Resolve<AppWindow>()
			?? throw new InvalidOperationException("AppWindow not found in services");
	}
}