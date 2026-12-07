using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.ShowCase.ViewModels;

public sealed partial class XmlPageViewModel : ObservableObject
{
    /// <summary>The sample source rendered by the page's <c>XmlView</c>.</summary>
    [ObservableProperty]
    public partial string? Source { get; set; }

    /// <summary>Assigns the sample source shown by the page.</summary>
    public void Load()
    {
        Source = Sample;
    }

    private const string Sample = """
        <?xml version="1.0" encoding="utf-8"?>
        <!-- A configuration document with attributes and nesting. -->
        <configuration>
          <appSettings>
            <add key="theme" value="light" />
            <add key="maxWidth" value="918" />
          </appSettings>
          <connectionStrings>
            <add name="main"
                 provider="sqlite"
                 connectionString="Data Source=app.db" />
          </connectionStrings>
          <logging level="debug">
            <target name="file" path="logs/app.log" />
          </logging>
        </configuration>
        """;
}