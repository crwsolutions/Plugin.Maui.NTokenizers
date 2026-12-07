using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

public sealed partial class TypeScriptPageViewModel : ObservableObject
{
    /// <summary>The sample source rendered by the page's <c>TypeScriptView</c>.</summary>
    [ObservableProperty]
    public partial string? Source { get; set; }

    /// <summary>Assigns the sample source shown by the page.</summary>
    public void Load()
    {
        Source = Sample;
    }

    private const string Sample = """
        // Interfaces, generics and async/await.
        interface FetchResult<T> {
            readonly ok: boolean;
            readonly data: T | null;
            readonly error?: string;
        }

        async function fetchJson<T>(url: string): Promise<FetchResult<T>> {
            try {
                const response = await fetch(url);
                if (!response.ok) {
                    return { ok: false, data: null, error: `HTTP ${response.status}` };
                }
                return { ok: true, data: (await response.json()) as T };
            } catch (error) {
                return { ok: false, data: null, error: String(error) };
            }
        }

        const result = await fetchJson<number[]>("/api/numbers");
        console.log(result.data?.length ?? 0);
        """;
}