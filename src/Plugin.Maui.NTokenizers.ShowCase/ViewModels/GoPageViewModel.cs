using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

public sealed partial class GoPageViewModel : ObservableObject
{
    /// <summary>The sample source rendered by the page's <c>GoView</c>.</summary>
    [ObservableProperty]
    public partial string? Source { get; set; }

    /// <summary>Assigns the sample source shown by the page.</summary>
    public void Load()
    {
        Source = Sample;
    }

    private const string Sample = """
        // Goroutines, channels and slices.
        package main

        import (
            "fmt"
            "sync"
        )

        func worker(id int, jobs <-chan int, results chan<- int, wg *sync.WaitGroup) {
            defer wg.Done()
            for job := range jobs {
                results <- job * 2
            }
        }

        func main() {
            jobs := make(chan int, 3)
            results := make(chan int, 3)
            var wg sync.WaitGroup
            for w := 1; w <= 2; w++ {
                wg.Add(1)
                go worker(w, jobs, results, &wg)
            }
            for _, job := range []int{1, 2, 3} {
                jobs <- job
            }
            close(jobs)
            wg.Wait()
            close(results)
            fmt.Println("done")
        }
        """;
}