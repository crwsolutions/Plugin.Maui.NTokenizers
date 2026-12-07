---
title: Fenced CodeBlock rendering with syntax highlighting + per-language standalone code views
status: done
created: 2026-12-07
summary: Fenced code blocks render in MarkdownView with 4-role syntax highlighting, a two-tone header strip with a copy button and a quiet in-band language chip; 17 per-language standalone views (CSharpView, PythonView, ...) render a single language's source on the same core, without frame — each with its own ShowCase page. Views move to Views/Markdown + Views/Code, and the shared GraphicsView plumbing is extracted to an internal base first.
---

# Fenced CodeBlock + per-language code views

Today a ` ```lang ` fence arrives as a `CodeBlock` token and is skipped (the core's default
case). After this work the fence renders as a highlighted pre block — monospace runs, the
four semantic roles colored (keyword, string, comment, number), a two-tone header strip
with a copy button on top, a quiet language chip as the first line of the band — and the
same rendering core powers 17 new standalone views (`CSharpView` … `YamlView`) that show
one language's source with no frame at all. The tokenizer does all parsing; the renderer
only maps token roles to colors.

## What changes

### Stream facts (verified with the probe project, 2026-12-07)

- A known-language fence streams **language token classes, not `MarkdownToken`**:
  `CSharpCodeBlockMetadata.ParseInlinesAsync(Func<CSharpToken, Task>)` yields `CSharpToken`s
  (`TokenType` + `Value`: `Keyword`, `StringValue`, `Comment`, `Number`, `Identifier`,
  operators, punctuation, `Whitespace`). Each of the 17 languages has its own metadata type
  and token enum (C, Cpp, CSharp, Css, Go, Html, Java, Json, Kotlin, Python, Rust, Sql,
  Swift, Toml, TypeScript, Xml, Yaml).
- An unknown/empty-language fence yields `GenericCodeBlockMetadata : CodeBlockMetadata<MarkdownToken>`
  — its sub-document is plain `Text` tokens, the exact shape the indented-code path already
  handles.
- **HTML nests sub-parses** (probe-verified 2026-12-07, confirmed in `HtmlTokenizer`
  source): a ```html fence streams fine-grained `HtmlToken`s (`ElementName`,
  `AttributeName`, `AttributeValue`, `Comment`, `DocumentTypeDeclaration`, ...), and
  `<style>` / `<script>` arrive as `StyleElement` / `ScriptElement` container tokens (empty
  value) whose metadata are `CssCodeBlockMetadata` (stops at `</style>`) and
  `TypeScriptCodeBlockMetadata` (language `"javascript"`, stops at `</script>`) — the CSS
  and TypeScript tokenizers do the work, and the HTML tokenizer re-emits the closing tag
  right after the container token. The sub-parse is **mandatory**: the handler must call
  `metadata.ParseInlinesAsync` on those tokens when it sees them, or the shared reader
  never advances and the CSS/JS content gets re-tokenized as HTML. HTML is the only
  language with nested containers (only `HtmlTokenizer` instantiates code metadata).
- ```js / ```javascript fences fold into `TypeScriptCodeBlockMetadata` (the tokenizer maps
  `js`/`javascript` onto TypeScript) — the recipe's metadata-type dispatch covers them
  without a special case.
- Fences **consume their own separator newlines** (no separator `Text` between or after
  fences in the dump) — like indented code, the recipe must set the pending block
  separation itself (deterministic, console model).
- The generic fence's content has **no trailing newline token** — the frame-family commit
  (`Commit` → `FinishLine`) closes the last line.
- Code `Whitespace` tokens include `'\n'` — that is content, not separation: the sink's
  `Write` already splits lines on `'\n'`. Leading spaces in monospace runs are preserved
  by the existing sink exemption (pre semantics).

### Folder restructure (first steps, no behavior change)

`Views/Markdown/` receives the four public root files (`MarkdownView.cs`, `MarkdownStyle.cs`,
`CustomContainerPalette.cs`, `LinkClickedEventArgs.cs`); `Views/Code/` is the new home of the
code views. **Namespaces stay `Plugin.Maui.NTokenizers`** — pure moves, no API break. The
shared `GraphicsView` plumbing (ops list, `SharedCoreOpQueue`, `SharedCoreSink`,
`MarkdownRenderer`, drawable, canvas-ready rebuild, measure/space-advance, font resolution,
height tracking, `ContentHeight`) is extracted verbatim into an internal abstract base
(working name `Internal/CoreViewBase.cs`); `MarkdownView` derives from it with its public
API and behavior unchanged. This extraction is the restructuring the second host needs —
it lands first, gated by a byte-identical golden dump.

### Code style API — "veel maar simpel"

- `Views/Code/CodePalette.cs` — `public sealed record CodePalette(Color Keyword, Color
  StringValue, Color Comment, Color Number)` plus a static `Default` instance: the one
  source of the standard colors (GitHub/VS-light taste, **not** the terminal ANSI colors —
  a documented model decision).
- 17 × `Views/Code/<Lang>/<Lang>Style.cs` — `public sealed class CSharpStyle { ... }` with
  the four settable role colors, each defaulting from `CodePalette.Default`. Every
  language's defaults are the same colors; each language is independently restylable.
- `Views/Code/CodeStyles.cs` — `public static class CodeStyles` with 17 typed settable
  properties (`CodeStyles.CSharp`, `CodeStyles.Json`, ...): the collection point where all
  styles ultimately come together. Views and the fenced recipe both render from these
  instances (one source of truth); a consumer restyles by setting properties on the
  registry entry or replacing it.
- `MarkdownStyle` grows exactly one property: `CodeBlockHeaderBackground` (the header
  strip's color, a step darker than the existing `CodeBlockBackground` band). The chip and
  copy-icon paint is recipe/renderer geometry, and the role colors live in the style
  classes.

**Can a developer override the styles? Yes** — the v1 mechanism is app-wide, through the
registry:

```csharp
// Every C# surface follows: CSharpView instances and every fenced C# block.
CodeStyles.CSharp.Keyword = Colors.Navy;

// Or swap the whole style instance:
CodeStyles.Json = new JsonStyle { StringValue = Colors.DarkRed };
```

A style set this way applies to *every* view of that language. There is **no per-view
`Style` property in v1** (one view instance using a different style than the registry);
adding it later is trivial — one bindable defaulting to the registry entry. Likewise, a
standalone view's `Source` is a whole string: re-setting it cancels the parse and
re-parses everything. Incrementally appending code to a view (streaming the source like
`MarkdownView` streams text) is not part of v1 — that is all the earlier "streaming-
append" wording meant.

### The fenced block recipe — `Internal/SharedCore/Blocks/CodeBlock.cs`

One-line delegation in `SharedCoreContext.WriteTokenAsync`
(`case MarkdownTokenType.CodeBlock: await CodeBlock.WriteAsync(this, token);`). The recipe
mirrors the console's `WriteFencedCodeBlock` + `WireFencedCode` shape:

```mermaid
flowchart LR
    A[CodeBlock token] --> B[recipe: separation +<br/>header strip + band frame + chip line]
    B -->|typed fence| C[XView.WriteFencedAsync<br/>ColorFor switch → role color]
    B -->|unknown lang| D[preformatted child context<br/>plain Text path = indented code]
    C --> E[ISharedCoreWriter: monospace runs]
    D --> E
    E --> F[SharedCoreSink → MarkdownRenderer]
    G[Source string] --> H[XView: CSharpTokenizer parse]
    H --> C
```

- **Frame**: the same band declaration as `IndentedCodeBlock` (8 pt inset,
  `CodeBlockBackground`, no bar) — no renderer change; the band paints per contiguous run.
- **Chip**: when the metadata is a typed language metadata and `Language` is non-empty, the
  recipe writes the language name as a quiet first line inside the band (proportional,
  gray, body size — there is no per-run text scale, and adding one is out of scope), then
  `FinishLine`. Unknown/empty language → no chip, plain generic band. Confirmed in review
  round 1: the chip stays an in-band line; the header strip above the band hosts the copy
  button, not the language name.
- **Header strip + copy button** (moved into scope in review round 1): a two-tone strip
  above the band — background `MarkdownStyle.CodeBlockHeaderBackground` (new property,
  default a step darker than the `#F6F8FA` band, e.g. `#EAEEF2`), fixed height (~28 pt),
  full band width, copy icon right-aligned. Every fenced block gets one, known or unknown
  language. It is a genuinely new output kind, so it takes the sanctioned extension path:
  a new op `WriteCodeHeader` (`SharedCoreOp.cs`, `ISharedCoreWriter`, queue, sink, the
  view's `Apply`), stamped by the sink as `LayoutLine.CodeHeader` (background, height,
  icon rect). The renderer paints the strip and a vector copy icon (the same drawing
  approach as the picture icon). The view hit-tests clicks against the icon rect — the
  same pass that already hit-tests link segments — and copies the code text collected
  from the lines between this header and the end of the band run
  (`Clipboard.SetTextAsync`, failures silent, like `LinkClicked`). A click mid-stream
  copies what has rendered so far.
- **Dispatch**: a 17-arm pattern switch on the concrete metadata type (exactly the console's
  `WireFencedCode` shape), each arm one line into the language's internal statics; the
  fallback arm casts to `InlineMetadata<MarkdownToken>` and streams through a preformatted
  child context — the indented-code path, unchanged.
- **Separation**: `context.RequestBlockSeparation()` before the child, like indented code —
  the tokenizer gives no separator tokens around fences.

### Per-language views — `Views/Code/<Lang>/<Lang>View.cs`

`CodeViewBase` (public abstract, on `CoreViewBase`): a bindable `Source` string
(re-settable; each change cancels the parse, clears queue + ops, rebuilds, and re-parses on
a background task — the `MarkdownView.Text` pattern), an abstract parse hook, and a
`FinishLine` after the parse completes so the last line (which may lack a trailing newline)
closes. Layout metrics stay a `MarkdownStyle` on the base, consistent with `MarkdownView`.

Each language view is a thin public class; the language's rendering knowledge lives in the
same file as **internal statics** (a second type in the file, the `LayoutModels.cs`
pattern): the mapping switch, the typed fenced write the recipe calls, and the standalone
tokenizer parse. Two files per language — view + style:

```csharp
// Views/Code/CSharp/CSharpView.cs (shape)
public sealed class CSharpView : CodeViewBase
{
    protected override Task RunParseAsync(Stream stream, CancellationToken ct) =>
        CSharpTokenizer.Create().ParseAsync(stream, Encoding.UTF8, ct, t =>
        {
            Emit(t.Value, ColorFor(t.TokenType, CodeStyles.CSharp)); // monospace run
            return Task.CompletedTask;
        });

    internal static Color ColorFor(CSharpTokenType type, CSharpStyle style) => type switch
    {
        CSharpTokenType.Keyword     => style.Keyword,
        CSharpTokenType.StringValue => style.StringValue,
        CSharpTokenType.Comment     => style.Comment,
        CSharpTokenType.Number      => style.Number,
        _ => Colors.Black, // identifiers, operators, punctuation: neutral — grammar gets no color
    };

    internal static Task WriteFencedAsync(CSharpCodeBlockMetadata meta, CSharpStyle style, ISharedCoreWriter writer) => ...;
}
```

The switch is the console's `BaseInlineWriter.GetStyle` shape with the ANSI granularity
dropped: four roles, `_` neutral. Per-language mapping judgment (e.g. JSON `True`/`False`/
`Null` → keyword role, `PropertyName` → neutral) is made while writing each switch; the
neutral default is always safe. Names: `CView`, `CppView`, `CSharpView`, `CssView`,
`GoView`, `HtmlView`, `JavaView`, `JsonView`, `KotlinView`, `PythonView`, `RustView`,
`SqlView`, `SwiftView`, `TomlView`, `TypeScriptView`, `XmlView`, `YamlView` (+ matching
`*Style`). Views render from `CodeStyles.<Lang>` — no per-view style property in v1
(per-view override is an obvious later addition: one property defaulting to the registry).

**HTML is the one language that needs more than its switch** (probe-verified — see the
stream facts): its standalone parse and its fenced write share one helper that, on a
`StyleElement`/`ScriptElement` token, drives `metadata.ParseInlinesAsync` and maps the
nested `CssToken`/`TypescriptToken` through the same role mechanism — the nested content
renders with the nested language's own `ColorFor` and registry style
(`CodeStyles.Css` / `CodeStyles.TypeScript`), so a `<script>`'s strings are string-colored
exactly like a ```ts fence. The container token itself emits no run. Sketch of the mapping
judgments (settled while writing each switch): HTML — `ElementName` → keyword,
`AttributeValue` → string, `Comment` → comment; CSS — `Selector`/`PropertyName`/`AtRule`
→ keyword, `StringValue` → string, `Number` → number, `Comment` → comment (a plain
property name arrives as `Identifier` — it stays neutral, since values are `Identifier`
too).

### ShowCase + docs

- `example_text.md` gains a fenced C# block (the streaming demo then shows highlighting
  live; the existing info-string-less fence inside the blockquote becomes the nesting +
  generic-path case — both currently render nothing).
- **One ShowCase page per standalone view**: 17 pages (`CSharpPage`, `PythonPage`, …,
  `YamlPage`), each hosting its language view with a representative sample source — one
  page per solo language viewer (review round 1); the HTML sample includes `<style>` and
  `<script>` blocks so the nested sub-parse is exercised. They follow the existing
  Home/Streaming/Styling pattern: a `ShellContent` entry per page in `AppShell.xaml`
  (flyout), plain XAML + MVVM — `Pages/<Lang>Page.xaml` + code-behind, the sample source
  in `ViewModels/<Lang>PageViewModel.cs` (loaded from `OnNavigatedTo`), view models
  registered in `MauiProgram.cs`. (Rework 2026-12-07 at Colin's request: the first
  implementation was code-only pages on a shared `CodeSamplePage` base, which he could
  not validate.)
- `AGENTS.md`: `CodeBlock` moves to handled; new sections for the code views, the style
  API, the header strip + copy button and the model decisions (palette values, chip,
  dispatch home, generic path); the stream facts above join the quirks list.

## Steps

- [x] 1. Move the four public root files into `Views/Markdown/` (git mv, namespaces
  unchanged); build green.
- [x] 2. Extract `Internal/CoreViewBase.cs` from `MarkdownView` (plumbing verbatim);
  `MarkdownView` derives, public API and behavior unchanged; golden dump byte-identical.
- [x] 3. Add `CodePalette` (record + `Default`), the 17 `*Style` classes and `CodeStyles`;
  build green.
- [x] 4. Add `CodeViewBase` (Source + abstract parse hook on `CoreViewBase`); build green.
- [x] 5. Add the 17 `<Lang>View.cs` files (public view + internal statics: `ColorFor`
  switch, `WriteFencedAsync`, source parse); build green.
- [x] 6. Add the `WriteCodeHeader` op kind end-to-end (`SharedCoreOp.cs`,
  `ISharedCoreWriter`, queue, sink stamp, renderer strip + copy-icon paint, view
  hit-test → `Clipboard`) and the `CodeBlockHeaderBackground` style property; build green.
- [x] 7. Add `Blocks/CodeBlock.cs` + the `CodeBlock` dispatch case + strip emission +
  chip + generic fallback; build green.
- [x] 8. Golden + live verification of the fenced rendering (extend `example_text.md`,
  dump, screenshots — including the fence-in-quote nesting, the strip and a copy click).
- [x] 9. ShowCase: 17 language pages (plain XAML + MVVM) + flyout entries + `AGENTS.md`
  update; final build + screenshots.

## How it is verified

- [x] `dotnet build src/Plugin.Maui.NTokenizers.ShowCase/Plugin.Maui.NTokenizers.ShowCase.csproj -c Debug -f net11.0-windows10.0.19041.0` green after every step (stop a running ShowCase first). Final build 2026-12-07: 0 warnings / 0 errors.
- [x] Step 2: the sink golden dump before/after the extraction is **byte-identical** and the screenshot visually identical — the refactor changes nothing. Verified 2026-12-07 during the extraction.
- [x] Step 8: golden dump of the extended document shows, per fenced block: the `CodeHeader` strip line, the chip line, and code lines carrying the band stamp at the 8 pt inset, role-colored segments, blank-line separation before/after, and the quote-nested fence composing its band inside the quote frame; live check: clicking a fenced block's copy icon puts its code on the clipboard. Screenshots via `maui-devflow` (activate the MCP first — it is currently inactive). Verified 2026-12-07: dump confirmed for both fences, screenshots match, and the copy click (OS-level pointer injection — WinUI blocks DevFlow point taps) put the exact code on the clipboard; the leading-blank-line bug the click exposed (`j > headerIndex` prepends a newline before the first line) is fixed via `sb.Length > 0`, and the golden-dump probe is removed with a byte-identical re-verified render.
- [x] Step 9: build green with all 17 language pages registered; live spot-check of four representative pages (C#, JSON, YAML, HTML) showing highlighted source with no band/frame — the HTML page must show its `<style>`/`<script>` content highlighted (the nested sub-parse works; no CSS re-tokenized as HTML) — and every flyout entry navigating. Verified 2026-12-07: C# (keywords/strings/comments), JSON (keys/strings/numbers/literals), YAML (anchors/aliases) and HTML all render correctly with no frame or band; the HTML page's `<script>` sub-parse colors TypeScript keywords/strings and its `<style>` sub-parse colors CSS selectors blue and numbers green (property names stay neutral — the tokenizer emits `Identifier`, not `PropertyName`, for them; same as the standalone ```css fence); the flyout lists all 17 entries and all four spot-check routes navigated. The pages were then reworked to plain XAML + MVVM the same day at Colin's request (the first code-only implementation on a shared `CodeSamplePage` base was hard to validate): 17 `Pages/<Lang>Page.xaml` + code-behind, the sample source in `ViewModels/<Lang>PageViewModel.cs`, all view models registered in `MauiProgram.cs`, each page loading its sample from `OnNavigatedTo`. After the rework the build is green (0 warnings / 0 errors) and C#, JSON, HTML (nested sub-parse), C (literal `\n` sample) and Home were re-verified live — all render correctly through the view-model binding.

## Decisions

| Decision | Choice | Why |
| --- | --- | --- |
| Colored roles | 4 (keyword, string, comment, number); identifier/punctuation/operators neutral; no bold, no italic | Color must carry meaning, grammar gets none; the bold keyword in the reference image was judged a mistake |
| Palette values | Keyword `#0000FF`, string `#A31515`, comment `#008000`, number `#098658` (kept per review round 1; tunable during the golden check) | GitHub/VS-light taste on the `#F6F8FA` band; the console's ANSI colors are the artifact we reject |
| Chip | Quiet first line inside the band (proportional gray, body size) | Review round 1 confirmed the in-band line; zero new machinery, forward-only |
| Header strip + copy button | In scope (review round 1): `WriteCodeHeader` op → `CodeHeader` line stamp → renderer strip + icon → clipboard | Moved out of Out of Scope by Colin; a new op kind is the sanctioned path for new output; the copy source is the lines rendered so far (streaming-safe) |
| Header background | New `MarkdownStyle.CodeBlockHeaderBackground` (default a step darker than the band) | Sibling of the existing `CodeBlockBackground`; keeps the strip restylable |
| Dispatch home | The recipe's 17-arm switch (console `WireFencedCode` shape); `CodeStyles` stays a pure style collection | Block-specific meaning lives in the recipe; the registry is Colin's "verzamelpunt", not a dispatcher |
| Per-language knowledge | Internal statics in the view file (mapping switch + typed writes) — two files per language | "The view carries its mapping"; fewest files; statics are internal, so no API surface |
| Style source | `CodeStyles.<Lang>` static instances; views and recipe render from them; no per-view style property in v1 | One source of truth; restyling is one place; per-view override is a trivial later addition |
| Unknown language | Plain preformatted path (indented-code shape), no chip | `GenericCodeBlockMetadata` already streams `MarkdownToken`s — reuse, don't reinvent |
| HTML `<style>`/`<script>` | The handler drives the nested sub-parse (mandatory); nested CSS/JS renders with the nested language's mapping + registry style | Probe-verified: skipping the sub-parse desyncs the stream; reusing the nested language's switch is zero new machinery — the tokenizer's own delegation is a fact, not coupling |
| Plumbing | Extract `CoreViewBase` first, gated by a byte-identical golden dump | The second host needs it; the refactor is mechanical and verifiable |
| Code view source | Bindable `Source` string — whole string, re-parsed on change | Matches `MarkdownView.Text`; incremental streaming append is out of scope (re-set re-parses) |

## Risks

- The `MarkdownView` extraction touches a verified control — mitigated by the byte-identical golden-dump gate (step 2) before anything new lands.
- `WriteCodeHeader` is the second genuinely new op kind — it touches the queue/sink/view plumbing; gated by the golden dump (step 8) and the live copy-click check.
- Per-language token enums vary (JSON has `True`/`False`/`Null`, XML tag names, ...); the neutral `_` default is always safe and each switch is a few lines, so a wrong role guess is a one-line fix.
- `maui-devflow` MCP is inactive — screenshots need `alta mcp activate maui-devflow` (or a manual launch by Colin; never block on the GUI app).

## Out of scope

- Tables (the region family — next in the planned order, untouched here).
- Dark mode; the palette is light-theme only.
- Per-view `Style` property (overriding is app-wide via `CodeStyles` in v1) and incremental
  streaming append of a view's `Source` (re-setting it re-parses the whole string).
- Horizontal scrolling for long code lines — they wrap like any content (over-wide words overflow unsplit, existing sink behavior).