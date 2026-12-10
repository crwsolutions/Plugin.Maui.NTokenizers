using Microsoft.Maui.Devices;

namespace Plugin.Maui.NTokenizers.AiChat.App;

/// <summary>
/// The app window: a chat, so the initial window is portrait and modest — sized in
/// the constructor (the NCockpit pattern), clamped to the display and centred.
/// </summary>
public partial class AppWindow : Window
{
    public AppWindow(ChatPage chatPage)
    {
        InitializeComponent();
        Page = chatPage;

        var desiredWidth = 480.0;
        var desiredHeight = 800.0;

        // MainDisplayInfo's dimensions are in display units (DIP) — the NCockpit pattern.
        var mainDisplay = DeviceDisplay.Current.MainDisplayInfo;
        Width = Math.Min(mainDisplay.Width, desiredWidth);
        Height = Math.Min(mainDisplay.Height, desiredHeight);
        X = (mainDisplay.Width - Width) / 2;
        Y = (mainDisplay.Height - Height) / 2;
    }
}