# Plugin.Maui.NTokenizers

**Markdown that types itself.**

[▶ See it in action on YouTube](https://www.youtube.com/shorts/FJ9B4je4n3E)

A streaming Markdown renderer for .NET MAUI. Hand `MarkdownView` a token stream and it paints the
document while the text is still arriving — paragraphs grow, tables inflate row by row, code blocks
light up as the tokenizer finds the keywords. Drop it in a `ScrollView` and your AI chat answers
itself in real time. No WebView, no HTML, no JavaScript bundle the size of a small country: every
pixel is painted on a canvas.

![ShowCase app rendering Markdown with MarkdownView](https://raw.githubusercontent.com/crwsolutions/Plugin.Maui.NTokenizers/main/assets/showcase.png)

*The ShowCase app on Windows: emoji glyphs, ordered lists on a fixed marker gutter, nested
blockquotes, code inside a quote, footnotes and callout containers — all of it `MarkdownView`,
all of it canvas.*

## Why?

Your LLM does not reply all at once, and neither should your UI. Most Markdown controls want the
finished string; `MarkdownView` wants the stream. Feed it a `Stream` from your chat client and the
lines appear as the tokens land, laid out live with real wrapping, gutters and frames — not a
placeholder that pops in when the model finally stops talking.

- **Streaming first.** The control renders a token stream as it arrives and grows vertically inside
  its parent `ScrollView`. When the stream ends, the document is done; nothing is buffered in
  between, and `CapturedSource` hands the raw markdown back for your conversation history.
- **Full token coverage.** Headings, bold/italic/strikethrough/highlight, sub- and superscript,
  ordered and unordered lists (nested to your heart's content, markers on a fixed gutter so every
  item lines up), nested blockquotes, footnotes, callout containers (`::: tip` … `:::`), emoji,
  typographic replacements, inline HTML, clickable links, and images as honest clickable
  placeholders by default — opt in and they render as real bitmaps: `DownloadImages = true`
  fetches over HTTP(S), or inject an `ImageResolver` for package files and custom schemes. A
  failed fetch leaves the placeholder standing; block images align Left/Center/Right.
- **Tables that grow while they stream.** A live region: rows and cells land as tokens arrive,
  columns size to content, the header tints, body rows stripe, and the table pans only when it
  cannot fit even at its floors.
- **Code that behaves.** Fenced blocks get a header strip with the language, four-role highlighting
  (keyword, string, comment, number) and a copy button that actually copies — mid-stream too. Wide
  code pans horizontally instead of wrapping; flip `WrapCode` if you prefer it wrapped. Plus 17
  standalone per-language views (`CSharpView` … `YamlView`) sharing the same engine.
- **Geometry with manners.** Prose wraps word-by-word and breaks mid-word only when a word is wider
  than the whole line; mixed-font runs share one baseline; a monospace space stays one monospace
  cell wide, because terminal semantics are terminal semantics.
- **Styled, not locked in.** One `MarkdownStyle` (colors, paddings, heading scales, container
  palettes, table tints) plus `Font`/`MonospaceFont` family names resolved through MAUI's font
  registration. A `CodeStyles` registry restyles every language surface app-wide.

## Quick start

```xml
<ScrollView>
    <md:MarkdownView Stream="{Binding AnswerStream}" />
</ScrollView>
```

```csharp
// Or from a string — re-setting cancels the parse and re-parses:
markdown.Text = "# Hello\n\n**Streaming** *markdown*, line by line.";

// Clicks open links (and image placeholders) for you:
markdown.LinkClicked += (s, e) => _ = Launcher.OpenAsync(e.Uri);

// Images stay honest placeholders until you opt in — then they render as bitmaps:
markdown.DownloadImages = true;   // fetch over HTTP(S); failures keep the placeholder
markdown.ImageResolver = url => LoadMyImageAsync(url);  // your handler wins over the toggle

// The raw markdown of the rendered document, once the parse ends:
// bind CapturedSource OneWayToSource — the string's arrival is the completion signal.
```

Fonts are ordinary MAUI fonts: register them with `ConfigureFonts` and name them on `Font` /
`MonospaceFont`. Unregistered names fall back silently; registered families register lazily at the
first layout that needs them.

## Under the hood

One core, two painting paths. The tokenizer (NTokenizers) feeds a frame-stack geometry sink that
composes every line — prefixes, bars, markers, bands, pan groups — and the renderer paints the
lines: Win2D on Windows, native cached-`Paint` text runs on Android so repaints stay cheap during
a pan. The op stream is forward-only, a resize is a replay, and a table region is the one sanctioned
exception that repaints while it grows.

## Try it

The repo carries two demo apps:

- **ShowCase** — every block family and all 17 code views, streamed or static, styled or plain.
- **AiChat.App** — a chat page talking to a local llama.cpp server; the assistant bubble *is* a
  `MarkdownView`, and its `CapturedSource` becomes the conversation history.

## Platforms

Targets `net11.0` and `net11.0-android` (the Android target carries the native system-monospace
path). The demo apps add iOS and Windows. Requires .NET MAUI 11.

## License

MIT — see [LICENSE](LICENSE).