using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

public sealed partial class CSharpPageViewModel : ObservableObject
{
    /// <summary>The sample source rendered by the page's <c>CSharpView</c>.</summary>
    [ObservableProperty]
    public partial string? Source { get; set; }

    /// <summary>Assigns the sample source shown by the page.</summary>
    public void Load()
    {
        Source = Sample;
    }

    private const string Sample = """
        // Records and LINQ — the modern C# shape.
        public record Product(string Name, decimal Price);

        public static class Shelf
        {
            public static decimal Total(IEnumerable<Product> items, decimal minPrice) =>
                items.Where(p => p.Price >= minPrice)
                     .OrderByDescending(p => p.Price)
                     .Sum(p => p.Price);

            public static string BestDeal(Product p) =>
                p.Price < 20m ? $"{p.Name} is a bargain" : $"{p.Name} at {p.Price:C}";
        }
        """;
}