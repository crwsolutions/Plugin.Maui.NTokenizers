using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

public sealed partial class CppPageViewModel : ObservableObject
{
    /// <summary>The sample source rendered by the page's <c>CppView</c>.</summary>
    [ObservableProperty]
    public partial string? Source { get; set; }

    /// <summary>Assigns the sample source shown by the page.</summary>
    public void Load()
    {
        Source = Sample;
    }

    // Plain raw string: backslashes stay literal on this toolchain, so the '\n' literal is safe.
    private const string Sample = """
        // Templates, RAII and the standard library.
        #include <iostream>
        #include <vector>
        #include <string>

        template <typename T>
        T largest_of(const std::vector<T> &values) {
            T best = values.front();
            for (const auto &value : values) {
                if (value > best) {
                    best = value;
                }
            }
            return best;
        }

        int main() {
            std::vector<int> numbers = { 4, 19, 7, 42 };
            std::cout << "largest: " << largest_of(numbers) << '\n';
            return 0;
        }
        """;
}