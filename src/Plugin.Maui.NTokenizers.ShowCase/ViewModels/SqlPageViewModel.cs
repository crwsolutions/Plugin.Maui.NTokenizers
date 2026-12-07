using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

public sealed partial class SqlPageViewModel : ObservableObject
{
    /// <summary>The sample source rendered by the page's <c>SqlView</c>.</summary>
    [ObservableProperty]
    public partial string? Source { get; set; }

    /// <summary>Assigns the sample source shown by the page.</summary>
    public void Load()
    {
        Source = Sample;
    }

    private const string Sample = """
        -- Joins, aggregation and a window function.
        SELECT
            c.region,
            COUNT(*)            AS orders,
            SUM(o.total)        AS revenue,
            RANK() OVER (ORDER BY SUM(o.total) DESC) AS revenue_rank
        FROM orders AS o
        INNER JOIN customers AS c
            ON c.id = o.customer_id
        WHERE o.placed_at >= '2026-01-01'
          AND o.status NOT IN ('cancelled', 'refunded')
        GROUP BY c.region
        HAVING SUM(o.total) > 1000
        ORDER BY revenue DESC
        LIMIT 10;
        """;
}