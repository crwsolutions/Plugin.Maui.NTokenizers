using Microsoft.Extensions.DependencyInjection;

namespace Plugin.Maui.NTokenizers.AiChat.App;

public partial class App : Application
{
	public App()
	{
		InitializeComponent();

#if ANDROID
		// The soft keyboard must resize the window, not pan it: MAUI's default
		// (Pan) slides the whole window up when the keyboard opens — the header
		// leaves the screen and the input bar hides behind the keyboard. The
		// manifest's android:windowSoftInputMode cannot win: MAUI re-applies this
		// app-level setting to the activity window at runtime (default Pan), so
		// Resize has to be set here — the App exists before any window is created.
		Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.Application
			.SetWindowSoftInputModeAdjust(
				this,
				Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.WindowSoftInputModeAdjust.Resize);
#endif
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		// The window is a registered service: it owns the page and its initial
		// size/position (the NCockpit pattern).
		return MauiProgram.Resolve<AppWindow>()
			?? throw new InvalidOperationException("AppWindow not found in services");
	}
}