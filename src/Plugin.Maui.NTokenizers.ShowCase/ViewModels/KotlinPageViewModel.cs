using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

public sealed partial class KotlinPageViewModel : ObservableObject
{
    /// <summary>The sample source rendered by the page's <c>KotlinView</c>.</summary>
    [ObservableProperty]
    public partial string? Source { get; set; }

    /// <summary>Assigns the sample source shown by the page.</summary>
    public void Load()
    {
        Source = Sample;
    }

    // Plain raw string: Kotlin's ${…} stays literal on this toolchain (no string interpolation).
    private const string Sample = """
        // Data classes, null safety and collection pipelines.
        data class Task(val title: String, val done: Boolean = false)

        fun summarize(tasks: List<Task>): String {
            val open = tasks.filter { !it.done }
            return when (open.size) {
                0 -> "All done!"
                1 -> "One task left: ${open[0].title}"
                else -> "${open.size} tasks remaining"
            }
        }

        fun main() {
            val tasks = listOf(Task("Write docs"), Task("Ship it", done = true))
            println(summarize(tasks))
        }
        """;
}