using System.ClientModel;
using System.Diagnostics;
using CommunityToolkit.Maui; // UseMauiCommunityToolkit lives here; not in the global usings
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging; // AddDebug (Debug-only call) is an extension here
using OpenAI;
using Plugin.Maui.NTokenizers.AiChat.App.ViewModels;

#if WINDOWS
using Microsoft.Maui.Handlers;
#if DEBUG
using Microsoft.Maui.DevFlow.Agent;
#endif
#elif ANDROID
using Microsoft.Maui.Handlers;
#endif

namespace Plugin.Maui.NTokenizers.AiChat.App;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.UseMauiCommunityToolkit()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
				fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
			});

        // The LLM config points at a local llama.cpp server — it speaks the OpenAI
        // chat-completions protocol and requires an API key value but ignores it;
        // the endpoint is the server's base URL (the SDK appends the path), so
        // swapping in OpenAI is "https://api.openai.com/v1/" plus a real key and
        // model. Android emulator note: the host's localhost is 10.0.2.2 from inside
        // the emulator.
        var endpoint = "http://localhost:8080/v1/";
		var modelId = "dummy";
		var key = "dummy"; // llama.cpp requires one, value ignored
        Debug.WriteLine($"Requested model: {modelId}");

		builder.Services.AddChatClient(new OpenAIClient(
					new ApiKeyCredential(key),
					new OpenAIClientOptions { Endpoint = new Uri(endpoint) })
			.GetChatClient(modelId)
			.AsIChatClient()
			.AsBuilder()
				.UseFunctionInvocation()
				.Build());

		// The chat service (resolving the chat client above) outlives the chat; the
		// chat page and its view model are per-navigation.
		builder.Services.AddSingleton<ChatService>();
		builder.Services.AddTransient<ChatPageViewModel>();
		builder.Services.AddTransient<ChatPage>();
		builder.Services.AddSingleton<AppWindow>();

#if WINDOWS
		// Enter sends on Windows (the demo's desktop keyboard affordance); Shift+Enter
		// falls through to the platform and inserts a newline. Other platforms send
		// through the Send button.
		EditorHandler.Mapper.AppendToMapping(nameof(ChatEditor), (handler, view) =>
		{
			if (view is not ChatEditor editor)
			{
				return;
			}
			if (handler.PlatformView is not Microsoft.UI.Xaml.Controls.TextBox textBox)
			{
				return;
			}

			// Ensure the native TextBox inserts newlines on Shift+Enter (the growth is
			// the Editor's AutoSize="TextChanges" in XAML — setting the native Height
			// here would fight that and freeze the box).
			textBox.AcceptsReturn = true;


            var transparentBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
            var blackBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Black);

            // 1. Transparent background (all states)
            handler.PlatformView.Background = transparentBrush;
            handler.PlatformView.Resources["TextControlBackground"] = transparentBrush;
            handler.PlatformView.Resources["TextControlBackgroundPointerOver"] = transparentBrush;
            handler.PlatformView.Resources["TextControlBackgroundFocused"] = transparentBrush;
            handler.PlatformView.Resources["TextControlBackgroundDisabled"] = transparentBrush;

            // 2. Black text colour (all states)
            handler.PlatformView.Foreground = blackBrush;
            handler.PlatformView.Resources["TextControlForeground"] = blackBrush;
            handler.PlatformView.Resources["TextControlForegroundPointerOver"] = blackBrush;
            handler.PlatformView.Resources["TextControlForegroundFocused"] = blackBrush;

            // 3. Remove the underline and borders entirely
            handler.PlatformView.BorderThickness = new Microsoft.UI.Xaml.Thickness(0);
            handler.PlatformView.BorderBrush = transparentBrush;
            handler.PlatformView.Resources["TextControlBorderBrush"] = transparentBrush;
            handler.PlatformView.Resources["TextControlBorderBrushPointerOver"] = transparentBrush;
            handler.PlatformView.Resources["TextControlBorderBrushFocused"] = transparentBrush;
            handler.PlatformView.Resources["TextControlBorderThemeThickness"] = new Microsoft.UI.Xaml.Thickness(0);
            handler.PlatformView.Resources["TextControlBorderThemeThicknessFocused"] = new Microsoft.UI.Xaml.Thickness(0);

            textBox.PreviewKeyDown += (_, args) =>
			{
				// WinUI 3's KeyRoutedEventArgs.KeyStatus carries no modifier info, so the
				// Shift check reads the keyboard state directly.
				if (args.Key == Windows.System.VirtualKey.Enter && !IsShiftDown())
				{
					args.Handled = true;
					editor.NotifySendRequested();
				}
			};
		});
#endif

#if ANDROID
		// The Android Editor maps to a native EditText whose AppCompat theme background
		// (abc_edit_text_material) draws an underline that takes the accent color when the
		// field is focused. The handler does not apply XAML's BackgroundColor to the
		// platform EditText, so that underline survives every state. Clear the background
		// tint — the drawable's color for every state, focused included — at handler-mapping
		// time, mirroring the Windows mapper. (SO 76098413; iOS draws no underline.)
		EditorHandler.Mapper.AppendToMapping(nameof(ChatEditor), (handler, view) =>
		{
			if (handler.PlatformView is Android.Views.View platformView)
			{
				platformView.BackgroundTintList =
					Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent);
			}
		});
#endif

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

	private static IServiceProvider? s_services;

#if WINDOWS
	private const int VK_SHIFT = 0x10;

	[System.Runtime.InteropServices.DllImport("user32.dll")]
	private static extern short GetAsyncKeyState(int vKey);

	private static bool IsShiftDown() => (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0;
#endif
}
