namespace Plugin.Maui.NTokenizers;

/// <summary>
/// The collection point where all code styles come together: one registry entry per
/// language, rendered by the standalone code view and the fenced-code recipe alike (one
/// source of truth). Restyle a language app-wide by setting a property on its entry or by
/// replacing the instance:
/// <code>
/// CodeStyles.CSharp.Keyword = Colors.Navy;                       // every C# surface follows
/// CodeStyles.Json = new JsonStyle { StringValue = Colors.DarkRed };
/// </code>
/// </summary>
public static class CodeStyles
{
    /// <summary>Style of the C language (<c>CView</c> and every ```c block).</summary>
    public static CStyle C { get; set; } = new();

    /// <summary>Style of the C++ language (<c>CppView</c> and every ```cpp block).</summary>
    public static CppStyle Cpp { get; set; } = new();

    /// <summary>Style of the C# language (<c>CSharpView</c> and every ```csharp block).</summary>
    public static CSharpStyle CSharp { get; set; } = new();

    /// <summary>Style of CSS (<c>CssView</c>, fenced blocks and HTML <c>&lt;style&gt;</c> content).</summary>
    public static CssStyle Css { get; set; } = new();

    /// <summary>Style of the Go language (<c>GoView</c> and every ```go block).</summary>
    public static GoStyle Go { get; set; } = new();

    /// <summary>Style of HTML (<c>HtmlView</c> and every ```html block).</summary>
    public static HtmlStyle Html { get; set; } = new();

    /// <summary>Style of the Java language (<c>JavaView</c> and every ```java block).</summary>
    public static JavaStyle Java { get; set; } = new();

    /// <summary>Style of JSON (<c>JsonView</c> and every ```json block).</summary>
    public static JsonStyle Json { get; set; } = new();

    /// <summary>Style of the Kotlin language (<c>KotlinView</c> and every ```kotlin block).</summary>
    public static KotlinStyle Kotlin { get; set; } = new();

    /// <summary>Style of the Python language (<c>PythonView</c> and every ```python block).</summary>
    public static PythonStyle Python { get; set; } = new();

    /// <summary>Style of the Rust language (<c>RustView</c> and every ```rust block).</summary>
    public static RustStyle Rust { get; set; } = new();

    /// <summary>Style of SQL (<c>SqlView</c> and every ```sql block).</summary>
    public static SqlStyle Sql { get; set; } = new();

    /// <summary>Style of the Swift language (<c>SwiftView</c> and every ```swift block).</summary>
    public static SwiftStyle Swift { get; set; } = new();

    /// <summary>Style of TOML (<c>TomlView</c> and every ```toml block).</summary>
    public static TomlStyle Toml { get; set; } = new();

    /// <summary>Style of TypeScript (<c>TypeScriptView</c>, fenced blocks and HTML
    /// <c>&lt;script&gt;</c> content — the tokenizer maps js/javascript onto TypeScript).</summary>
    public static TypeScriptStyle TypeScript { get; set; } = new();

    /// <summary>Style of XML (<c>XmlView</c> and every ```xml block).</summary>
    public static XmlStyle Xml { get; set; } = new();

    /// <summary>Style of YAML (<c>YamlView</c> and every ```yaml block).</summary>
    public static YamlStyle Yaml { get; set; } = new();
}