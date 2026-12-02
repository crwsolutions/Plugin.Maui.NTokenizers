using Microsoft.UI.Xaml;

// Windows-specific MAUI entry point. The template's Windows App derives from
// MauiWinUIApplication, which runs the WinUI message pump on an STA thread and
// calls CreateMauiApp inside the WinUI lifecycle. This is required because
// UseMauiApp's RemapForControls touches WinUI COM (FocusManager) which needs
// the WinRT apartment established — running it from a plain MTA Main throws
// COMException 0x8001010E during Element's static constructor.
namespace Plugin.Maui.NTokenizers.ShowCase.WinUI;

/// <summary>
/// Provides application-specific behavior to supplement the default Application class.
/// </summary>
public partial class App : MauiWinUIApplication
{
    /// <summary>
    /// Initializes the singleton application object. This is the first line of
    /// authored code executed, and as such is the logical equivalent of main()
    /// or WinMain().
    /// </summary>
    public App()
    {
        this.InitializeComponent();
    }

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
