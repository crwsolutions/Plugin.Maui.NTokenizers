using Plugin.Maui.NTokenizers.ShowCase.ViewModels;

namespace Plugin.Maui.NTokenizers.ShowCase.Pages;

using IImage = Microsoft.Maui.Graphics.IImage;

public partial class ImagesHandlerPage : ContentPage
{
    public ImagesHandlerPage(ImagesHandlerViewModel viewModel)
    {
        BindingContext = viewModel;
        InitializeComponent();

        // The resolver is a Func, not a bindable: the page (not the view model)
        // injects it. The handler wins over the download toggle, which stays off.
        Markdown.ImageResolver = LoadAppImage;

        AlignLeft.CheckedChanged += OnAlignmentChecked;
        AlignCenter.CheckedChanged += OnAlignmentChecked;
        AlignRight.CheckedChanged += OnAlignmentChecked;
    }

    protected override void OnNavigatedTo(NavigatedToEventArgs args)
    {
        base.OnNavigatedTo(args);

        if (BindingContext is ImagesHandlerViewModel vm)
        {
            vm.Load();
            SetAlignmentCheck(vm.ImageAlignment);
        }
    }

    private void SetAlignmentCheck(MarkdownImageAlignment alignment) =>
        (alignment switch
        {
            MarkdownImageAlignment.Center => AlignCenter,
            MarkdownImageAlignment.Right => AlignRight,
            _ => AlignLeft,
        }).IsChecked = true;

    private void OnAlignmentChecked(object? sender, CheckedChangedEventArgs e)
    {
        if (!e.Value)
        {
            return;
        }

        var alignment = ReferenceEquals(sender, AlignCenter)
            ? MarkdownImageAlignment.Center
            : ReferenceEquals(sender, AlignRight)
                ? MarkdownImageAlignment.Right
                : MarkdownImageAlignment.Left;

        if (BindingContext is ImagesHandlerViewModel vm && vm.ImageAlignment != alignment)
        {
            vm.ImageAlignment = alignment;
        }
    }

    /// <summary>
    /// The custom-handler demo (the Offside MarkdownViewer use case): the app serves
    /// its own picture — dotnet_bot.png, embedded as a manifest resource (the one read
    /// path that works unpackaged — no package identity on Windows) — for every URL,
    /// decoded through the platform loader. One URL resolves to null on purpose: the
    /// placeholder stands, failures are silent.
    /// </summary>
    private static async Task<IImage?> LoadAppImage(string url)
    {
        if (url.Contains("null-me"))
        {
            // The demo's null-resolution case: the placeholder stands.
            return null;
        }

        try
        {
            using var source = typeof(ImagesHandlerPage).Assembly.GetManifestResourceStream("dotnet_bot.png")
                ?? throw new InvalidOperationException("dotnet_bot.png not found.");
            using var buffer = new MemoryStream();
            await source.CopyToAsync(buffer);
            buffer.Position = 0;

            Microsoft.Maui.Graphics.Platform.PlatformImageLoadingService loader = new();
            return loader.FromStream(buffer);
        }
        catch
        {
            // A missing resource or an undecodable file: the placeholder stands.
            return null;
        }
    }
}