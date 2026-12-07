namespace Plugin.Maui.NTokenizers.ShowCase;

/// <summary>
/// The C# source sample shared by the C# Streaming and C# Styling pages: the streaming
/// page pumps it through a <see cref="ChunkedStream"/> into a <c>CSharpView</c>, the
/// styling page renders it statically. Like the per-language page samples, it lives as
/// an inline string, not an embedded resource.
/// </summary>
public static class CSharpSample
{
    public const string Source = """
        // C# sample — the streaming and styling pages render this source.
        // The highlighter colors four roles: keywords blue, strings red,
        // comments green, numbers teal; everything else stays neutral.
        using System.Globalization;

        namespace Showcase.Samples;

        /// <summary>
        /// A tiny order report: LINQ composition, pattern matching and
        /// async output — the shape modern C# actually looks like.
        /// </summary>
        public record Order(string Id, string Customer, decimal Price, int Quantity, OrderStatus Status);

        public enum OrderStatus { Pending, Shipped, Delivered, Cancelled }

        public static class OrderReport
        {
            public static async Task EmitAsync(IEnumerable<Order> orders, TextWriter writer, CancellationToken token)
            {
                var totals = orders
                    .Where(o => o.Status != OrderStatus.Cancelled && o.Quantity > 0)
                    .GroupBy(o => o.Customer)
                    .OrderByDescending(g => g.Sum(o => o.Price * o.Quantity));

                foreach (var group in totals)
                {
                    token.ThrowIfCancellationRequested();

                    var total = group.Sum(o => o.Price * o.Quantity);
                    var label = total switch
                    {
                        >= 500m => "platinum",
                        >= 100m => "gold",
                        _ => "standard",
                    };

                    await writer.WriteLineAsync(string.Format(CultureInfo.InvariantCulture,
                        "{0,-20} {1,10:C} [{2}]", group.Key, total, label));
                }

                writer.Flush();
            }
        }
        """;
}
