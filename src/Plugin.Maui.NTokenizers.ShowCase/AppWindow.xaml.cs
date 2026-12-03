using Microsoft.Maui.Devices;

namespace Plugin.Maui.NTokenizers.ShowCase;

public partial class AppWindow : Window
{
    public AppWindow(MainPage page)
    {
        InitializeComponent();
        Page = page;

        // A compact, centered window makes the full UI fit in one screenshot.
        var desiredWidth = 900.0;
        var desiredHeight = 600.0;

        var mainDisplay = DeviceDisplay.Current.MainDisplayInfo;
        Width = Math.Min(mainDisplay.Width, desiredWidth);
        Height = Math.Min(mainDisplay.Height, desiredHeight);
        X = (mainDisplay.Width - Width) / 2;
        Y = (mainDisplay.Height - Height) / 2;
    }
}
