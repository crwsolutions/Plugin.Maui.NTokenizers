namespace Plugin.Maui.NTokenizers.AiChat.App;

/// <summary>
/// The chat input's Editor. Raises <see cref="SendRequested"/> when the platform's
/// send gesture fires — on Windows the handler in <see cref="MauiProgram"/> maps
/// Enter (without Shift) onto it; other platforms send through the Send button.
/// </summary>
public partial class ChatEditor : Editor
{
	public event EventHandler? SendRequested;

	internal void NotifySendRequested() => SendRequested?.Invoke(this, EventArgs.Empty);
}
