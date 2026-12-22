using Microsoft.Maui.Hosting;
using Microsoft.Extensions.Logging;
using Plugin.Maui.NTokenizers.ShowCase.ViewModels;

#if WINDOWS && DEBUG
using Microsoft.Maui.DevFlow.Agent;
#endif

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
            fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
            fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            fonts.AddFont("FiraCode-Regular.ttf", "Fira Code");
            fonts.AddFont("Fredoka-Regular.ttf", "Fredoka");
        });

        // Register window and shell
        builder.Services.AddSingleton<AppShell>();
        builder.Services.AddSingleton<AppWindow>();

        // Register viewmodels
        builder.Services.AddTransient<HomeViewModel>();
        builder.Services.AddTransient<StreamingViewModel>();
        builder.Services.AddTransient<StylingViewModel>();
        builder.Services.AddTransient<ImagesAutoViewModel>();
        builder.Services.AddTransient<ImagesHandlerViewModel>();
        builder.Services.AddTransient<CPageViewModel>();
        builder.Services.AddTransient<CppPageViewModel>();
        builder.Services.AddTransient<CSharpPageViewModel>();
        builder.Services.AddTransient<CSharpStreamingViewModel>();
        builder.Services.AddTransient<CSharpStylingViewModel>();
        builder.Services.AddTransient<CssPageViewModel>();
        builder.Services.AddTransient<GoPageViewModel>();
        builder.Services.AddTransient<HtmlPageViewModel>();
        builder.Services.AddTransient<JavaPageViewModel>();
        builder.Services.AddTransient<JsonPageViewModel>();
        builder.Services.AddTransient<KotlinPageViewModel>();
        builder.Services.AddTransient<PythonPageViewModel>();
        builder.Services.AddTransient<RustPageViewModel>();
        builder.Services.AddTransient<SqlPageViewModel>();
        builder.Services.AddTransient<SwiftPageViewModel>();
        builder.Services.AddTransient<TomlPageViewModel>();
        builder.Services.AddTransient<TypeScriptPageViewModel>();
        builder.Services.AddTransient<XmlPageViewModel>();
        builder.Services.AddTransient<YamlPageViewModel>();
#if DEBUG
        builder.Logging.AddDebug();
#if WINDOWS
        builder.AddMauiDevFlowAgent();
#endif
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
    /// Android entry point. iOS has its own entry point
    /// (Platforms\iOS\Program.cs); Windows uses the WinUI App entry point
    /// (Platforms\Windows\App.xaml.cs) instead.
    /// </summary>
#if ANDROID
    static void Main(string[] args)
    {
        CreateMauiApp();
    }
#endif
}
