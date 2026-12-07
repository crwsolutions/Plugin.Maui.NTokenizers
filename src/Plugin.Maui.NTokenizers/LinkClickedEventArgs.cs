namespace Plugin.Maui.NTokenizers;

/// <summary>
/// Carries the target of a clicked link — the event data of
/// <see cref="MarkdownGraphicsView.LinkClicked"/>.
/// </summary>
public sealed class LinkClickedEventArgs : EventArgs
{
    /// <summary>The absolute URI the link points to.</summary>
    public Uri Uri { get; }

    /// <summary>Creates the event data for a clicked link.</summary>
    public LinkClickedEventArgs(Uri uri) => Uri = uri;
}