using Microsoft.Maui.Devices;

namespace Plugin.Maui.NTokenizers.ShowCase;

public partial class AppWindow : Window
{
    public AppWindow(AppShell shell)
    {
        InitializeComponent();
        Page = shell;

        // A window wide enough for the flyout plus the markdown content, and tall enough
        // for a meaningful document; centered on the display.
        var desiredWidth = 1100.0;
        var desiredHeight = 700.0;

        var mainDisplay = DeviceDisplay.Current.MainDisplayInfo;
        Width = Math.Min(mainDisplay.Width, desiredWidth);
        Height = Math.Min(mainDisplay.Height, desiredHeight);
        X = (mainDisplay.Width - Width) / 2;
        Y = (mainDisplay.Height - Height) / 2;
    }
}
