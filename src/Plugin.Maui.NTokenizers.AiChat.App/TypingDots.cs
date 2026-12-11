namespace Plugin.Maui.NTokenizers.AiChat.App;

/// <summary>
/// A small "the assistant is responding" indicator: three dots whose brightness
/// travels across the row as a wave. Dropped into a bubble's placeholder slot
/// (shown while the assistant message is pending): the wave runs while the
/// control is loaded and visible and stops otherwise, so a hidden instance
/// animates nothing.
/// </summary>
public class TypingDots : HorizontalStackLayout
{
    // The wave: each dot fades up and back down; consecutive dots start one
    // stagger apart, so the bright spot travels across the row for as long as
    // the indicator shows. The pacing is deliberately slow and low-contrast —
    // a fast, high-contrast cycle reads as nervous.
    private const int DotCount = 3;
    private const double DotSize = 6;
    private const double RowHeight = 14; // the dots centre in this row's height
    private const double SpacingPx = 6;
    private const int FadeMs = 450;
    private const int StaggerMs = 220;
    private const double RestOpacity = 0.35;

    private readonly List<BoxView> _dots = new(DotCount);
    private CancellationTokenSource? _animation;

    public TypingDots()
    {
        Spacing = SpacingPx;
        HeightRequest = RowHeight;

        for (var i = 0; i < DotCount; i++)
        {
            var dot = new BoxView
            {
                WidthRequest = DotSize,
                HeightRequest = DotSize,
                CornerRadius = DotSize / 2, // circular
                VerticalOptions = LayoutOptions.Center,
                Color = DotColor,
                Opacity = RestOpacity,
            };
            _dots.Add(dot);
            Children.Add(dot);
        }

        Loaded += (_, _) => SyncAnimation();
        Unloaded += (_, _) => StopAnimation();
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == IsVisibleProperty.PropertyName)
            {
                SyncAnimation();
            }
        };
    }

    public static readonly BindableProperty DotColorProperty = BindableProperty.Create(
        nameof(DotColor),
        typeof(Color),
        typeof(TypingDots),
        Color.Parse("#2E803E"),
        propertyChanged: (sender, _, newValue) =>
        {
            foreach (var dot in ((TypingDots)sender)._dots)
            {
                dot.Color = (Color)newValue;
            }
        });

    /// <summary>The dots' colour (default: the chat's green accent).</summary>
    public Color DotColor
    {
        get => (Color)GetValue(DotColorProperty);
        set => SetValue(DotColorProperty, value);
    }

    // (Re)starts the wave while the control is loaded and visible, stops it
    // otherwise — safe to call at any point in the lifecycle.
    private void SyncAnimation()
    {
        if (_animation is not null && !IsVisible)
        {
            StopAnimation();
        }
        else if (_animation is null && IsVisible)
        {
            var cts = new CancellationTokenSource();
            _animation = cts;
            foreach (var (dot, index) in _dots.Select((d, i) => (d, i)))
            {
                _ = RunDotAsync(dot, index, cts.Token);
            }
        }
    }

    private void StopAnimation()
    {
        _animation?.Cancel();
        _animation = null;
    }

    private static async Task RunDotAsync(BoxView dot, int index, CancellationToken token)
    {
        try
        {
            // Phase offset: dot i starts one stagger behind dot 0 — the offset
            // persists, so the wave keeps travelling. The fades are short, so a
            // cancellation lands between them and the loop test ends the dot.
            await Task.Delay(index * StaggerMs, token);
            while (!token.IsCancellationRequested)
            {
                await dot.FadeToAsync(1.0, FadeMs, Easing.CubicInOut);
                await dot.FadeToAsync(RestOpacity, FadeMs, Easing.CubicInOut);
            }
        }
        catch (OperationCanceledException)
        {
            // Hidden or detached: the indicator stopped by design.
        }
    }
}