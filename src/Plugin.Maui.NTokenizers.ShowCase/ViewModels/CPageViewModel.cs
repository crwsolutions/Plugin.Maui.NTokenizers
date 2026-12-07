using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

public sealed partial class CPageViewModel : ObservableObject
{
    /// <summary>The sample source rendered by the page's <c>CView</c>.</summary>
    [ObservableProperty]
    public partial string? Source { get; set; }

    /// <summary>Assigns the sample source shown by the page.</summary>
    public void Load()
    {
        Source = Sample;
    }

    // Plain raw string: backslashes stay literal on this toolchain, so the printf "\n" is safe.
    private const string Sample = """
        /* A quick tour of C: structs, pointers and a macro. */
        #include <stdio.h>
        #include <stdlib.h>

        #define MAX_ITEMS 64

        typedef struct {
            const char *name;
            int count;
        } bucket;

        static int total(const bucket *items, int n) {
            int sum = 0;
            for (int i = 0; i < n; i++) {
                sum += items[i].count;
            }
            return sum;
        }

        int main(void) {
            bucket items[MAX_ITEMS] = { { "alpha", 3 }, { "beta", 7 } };
            printf("total: %d\n", total(items, 2));
            return 0;
        }
        """;
}