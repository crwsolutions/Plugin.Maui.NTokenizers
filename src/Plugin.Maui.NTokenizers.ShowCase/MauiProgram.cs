using Microsoft.Maui.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.DevFlow.Agent;

namespace Plugin.Maui.NTokenizers.ShowCase;

public static class MauiProgram
{
    /// <summary>
    /// Cross-platform app entry point. The Windows App (Platforms\Windows\App.xaml.cs)
    /// calls this from its CreateMauiApp override; non-Windows platforms use
    /// MauiProgram.Main.
    /// </summary>
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();
#if DEBUG
        builder.Logging.AddDebug();
        builder.AddMauiDevFlowAgent();
#endif
        return builder.Build();
    }

    /// <summary>
    /// Non-Windows entry point (Android/iOS/MacCatalyst). Windows uses the
    /// WinUI App entry point (Platforms\Windows\App.xaml.cs) instead.
    /// </summary>
#if !WINDOWS
    [System.Runtime.CompilerServices.RuntimeCompatibility]
    static void Main(string[] args)
    {
        CreateMauiApp();
    }
#endif
}
