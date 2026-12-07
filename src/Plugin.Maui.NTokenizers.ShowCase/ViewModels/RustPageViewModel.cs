using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

public sealed partial class RustPageViewModel : ObservableObject
{
    /// <summary>The sample source rendered by the page's <c>RustView</c>.</summary>
    [ObservableProperty]
    public partial string? Source { get; set; }

    /// <summary>Assigns the sample source shown by the page.</summary>
    public void Load()
    {
        Source = Sample;
    }

    private const string Sample = """
        // Ownership, patterns and iterators.
        #[derive(Debug)]
        struct Temperature(f64);

        impl Temperature {
            fn in_fahrenheit(&self) -> f64 {
                self.0 * 9.0 / 5.0 + 32.0
            }
        }

        fn classify(readings: &[Temperature]) -> Vec<&'static str> {
            readings.iter()
                .map(|t| match t.0 {
                    x if x < 0.0 => "freezing",
                    x if x < 20.0 => "cold",
                    _ => "warm",
                })
                .collect()
        }

        fn main() {
            let readings = [Temperature(21.0), Temperature(-3.5)];
            println!("{:?}", classify(&readings));
        }
        """;
}