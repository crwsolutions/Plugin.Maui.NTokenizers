using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

public sealed partial class JavaPageViewModel : ObservableObject
{
    /// <summary>The sample source rendered by the page's <c>JavaView</c>.</summary>
    [ObservableProperty]
    public partial string? Source { get; set; }

    /// <summary>Assigns the sample source shown by the page.</summary>
    public void Load()
    {
        Source = Sample;
    }

    private const string Sample = """
        // Annotations, generics and streams.
        import java.util.List;
        import java.util.stream.Collectors;

        public record Point(int x, int y) {
            public double distanceTo(Point other) {
                return Math.sqrt(Math.pow(x - other.x, 2) + Math.pow(y - other.y, 2));
            }
        }

        public class Demo {
            public static List<String> shoutAll(List<String> words) {
                return words.stream()
                            .map(w -> w.toUpperCase())
                            .collect(Collectors.toList());
            }
        }
        """;
}