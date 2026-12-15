---
layout: default
title: "Code Views"
---

# Code Views

17 standalone per-language views render one language's source on the same rendering core as [MarkdownView](/Plugin.Maui.NTokenizers/markdown) — no frame, no header strip, the same four-role highlighting (`CodeStyles`), and the same pan behaviour for over-wide source lines.

## Available views

`CView`, `CppView`, `CSharpView`, `CssView`, `GoView`, `HtmlView`, `JavaView`, `JsonView`, `KotlinView`, `PythonView`, `RustView`, `SqlView`, `SwiftView`, `TomlView`, `TypeScriptView`, `XmlView`, `YamlView` — all in the `Plugin.Maui.NTokenizers` namespace, all deriving from `CodeViewBase`.

## Usage

```xml
<ScrollView>
    <md:CSharpView Source="{Binding Source}" />
</ScrollView>
```

| Property | Type | Purpose |
|----------|------|---------|
| `Stream` | `Stream` | The source of truth: the parse consumes the stream token by token, so a chunked pump renders live. |
| `Source` | `string` | The whole source as a string. Re-setting cancels the parse and re-parses. |
| `MonospaceFont` | `string` | Monospace family (empty = platform default). |
| `Encoding` | `Encoding` | Byte-decode contract for `Stream` (UTF-8 default). |
| `WrapCode` | `bool` | Wrap wide source lines instead of panning (default `false`). |

## Coloring

Highlighting is four semantic roles — **keyword**, **string**, **comment**, **number** — in GitHub/VS-light colors (`CodePalette.Default`); identifiers, operators and punctuation stay neutral. Color carries meaning, grammar gets none.

Every language has a style entry in the `CodeStyles` registry — the one source of truth both the views and fenced code blocks in [MarkdownView](/Plugin.Maui.NTokenizers/markdown) render from. Restyle a language app-wide:

```csharp
CodeStyles.CSharp.Keyword = Colors.Navy;                    // every C# surface follows
CodeStyles.Json = new JsonStyle { StringValue = Colors.DarkRed };
```

Each `*Style` class (e.g. `CSharpStyle`) carries the four settable role colors, seeded from `CodePalette.Default`.

## Quirks from the tokenizer

- ```` ```js ```` / ```` ```javascript ```` fold onto TypeScript (`TypeScriptView`, `CodeStyles.TypeScript`).
- HTML is the only language with nested sub-parses: `<style>` and `<script>` inside an html fence render with the CSS and TypeScript mapping and registry styles.
- Unknown fences in `MarkdownView` fall back to the plain preformatted path — no coloring, same band and header strip.

See also: [Styling](/Plugin.Maui.NTokenizers/styling) for `MarkdownStyle` and the `WrapCode` mode.
