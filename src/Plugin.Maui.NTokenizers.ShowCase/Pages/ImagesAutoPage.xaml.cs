using Plugin.Maui.NTokenizers.ShowCase.ViewModels;

namespace Plugin.Maui.NTokenizers.ShowCase.Pages;

public partial class ImagesAutoPage : ContentPage
{
    public ImagesAutoPage(ImagesAutoViewModel viewModel)
    {
        BindingContext = viewModel;
        InitializeComponent();

        AlignLeft.CheckedChanged += OnAlignmentChecked;
        AlignCenter.CheckedChanged += OnAlignmentChecked;
        AlignRight.CheckedChanged += OnAlignmentChecked;
    }

    protected override void OnNavigatedTo(NavigatedToEventArgs args)
    {
        base.OnNavigatedTo(args);

        if (BindingContext is ImagesAutoViewModel vm)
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

        if (BindingContext is ImagesAutoViewModel vm && vm.ImageAlignment != alignment)
        {
            vm.ImageAlignment = alignment;
        }
    }
}