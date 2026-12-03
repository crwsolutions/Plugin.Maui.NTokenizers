using Microsoft.Maui.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.DevFlow.Agent;

namespace Plugin.Maui.NTokenizers.ShowCase;

public static class MauiProgram
{
    private static IServiceProvider? s_services;

    /// <summary>
    /// Cross-platform app entry point. The Windows App (Platforms\Windows\App.xaml.cs)
    /// calls this from its CreateMauiApp override; non-Windows platforms use
    /// MauiProgram.Main.
    /// </summary>
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();
        builder.ConfigureFonts(fonts =>
        {
            fonts.AddFont("FiraCode-Regular.ttf", "Fira Code");
            fonts.AddFont("JetBrainsMono-Regular.ttf", "JetBrains Mono");
        });
        builder.Services.AddTransient<MainViewModel>();
#if DEBUG
        builder.Logging.AddDebug();
        builder.AddMauiDevFlowAgent();
#endif
        var mauiApp = builder.Build();
        s_services = mauiApp.Services;
        return mauiApp;
    }

    /// <summary>Resolve a service from the built app's service provider.</summary>
    public static T? Resolve<T>() where T : class
    {
        return s_services?.GetService<T>();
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
