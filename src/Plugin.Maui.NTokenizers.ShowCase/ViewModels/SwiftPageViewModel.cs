using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

public sealed partial class SwiftPageViewModel : ObservableObject
{
    /// <summary>The sample source rendered by the page's <c>SwiftView</c>.</summary>
    [ObservableProperty]
    public partial string? Source { get; set; }

    /// <summary>Assigns the sample source shown by the page.</summary>
    public void Load()
    {
        Source = Sample;
    }

    // Plain raw string: Swift's \(…) interpolation survives as-is on this toolchain.
    private const string Sample = """
        // Optionals, guard and protocol extensions.
        protocol Greetable {
            var name: String { get }
            func greet() -> String;
        }

        extension Greetable {
            func greet() -> String {
                "Hello, \(name)!"
            }
        }

        struct Person: Greetable {
            let name: String
            let age: Int?
        }

        func describe(_ person: Person) {
            guard let age = person.age else {
                print("\(person.name): age unknown");
                return;
            }
            print("\(person.name) is \(age) — \(person.greet())");
        }
        """;
}