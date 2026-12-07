using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

public sealed partial class PythonPageViewModel : ObservableObject
{
    /// <summary>The sample source rendered by the page's <c>PythonView</c>.</summary>
    [ObservableProperty]
    public partial string? Source { get; set; }

    /// <summary>Assigns the sample source shown by the page.</summary>
    public void Load()
    {
        Source = Sample;
    }

    private const string Sample = """
        # Decorators, dataclasses and comprehensions.
        from dataclasses import dataclass
        from functools import lru_cache


        @lru_cache(maxsize=128)
        def fib(n: int) -> int:
            return n if n < 2 else fib(n - 1) + fib(n - 2)


        @dataclass(frozen=True)
        class Sample:
            name: str
            value: float


        def main() -> None:
            samples = [Sample("alpha", 1.5), Sample("beta", 2.5)]
            total = sum(s.value for s in samples if s.value > 2.0)
            print(f"total = {total}, fib(20) = {fib(20)}")


        if __name__ == "__main__":
            main()
        """;
}