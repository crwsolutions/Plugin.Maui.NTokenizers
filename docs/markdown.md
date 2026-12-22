---
layout: default
title: "Markdown View"
---

# MarkdownView

The streaming Markdown control. It renders the NTokenizers Markdown token stream as it arrives, growing vertically inside its parent `ScrollView` — the AI-chat pattern: paragraphs, lists, tables and code blocks appear while the text is still streaming.

## Usage

```xml
<ScrollView>
    <md:MarkdownView Stream="{Binding AnswerStream}" />
</ScrollView>
```

```csharp
// Or from a string:
markdown.Text = "# Hello\n\n**Streaming** *markdown*, line by line.";
```

The control sizes itself to its content (`HeightRequest` tracks the laid-out height); scrolling is delegated to the parent `ScrollView`. Never place it in a `StackLayout`.

## Properties

| Property | Type | Binding | Purpose |
|----------|------|---------|---------|
| `Stream` | `Stream` | TwoWay | The markdown source as a stream. Setting a new stream cancels the previous parse, clears the document, and starts a new parse. |
| `Text` | `string` | OneWay | The markdown as a string — convenient for binding from a ViewModel. Re-setting cancels and re-parses. Round-trips through UTF-8. |
| `IsStreaming` | `bool` | OneWayToSource | Whether a parse is in progress. Bind it to drive an activity indicator. |
| `CapturedSource` | `string` | OneWayToSource | The source captured verbatim when the parse reaches end of stream. The string's arrival is the completion signal — nothing left to await. |
| `CaptureError` | `string` | OneWayToSource | The parse's failure message, delivered the same way. A cancelled parse reports nothing. |
| `Font` | `string` | — | Body font family name (empty = system default). |
| `MonospaceFont` | `string` | — | Monospace family for inline code and code blocks (empty = platform default). |
| `WrapCode` | `bool` | — | Wrap wide code at prose granularity instead of panning horizontally (default `false`). |
| `ImageResolver` | `Func<string, Task<IImage?>>` | — | The app's image resolver: returns the bitmap for a URL (package files, auth, custom schemes). Wins over `DownloadImages`. |
| `DownloadImages` | `bool` | TwoWay | Fetch images over HTTP(S) and render the bitmaps (default `false` — every image is a clickable placeholder). |
| `ImageAlignment` | `MarkdownImageAlignment` | TwoWay | Block image alignment — Left/Center/Right inside the frame's content box (default `Left`). |
| `Foreground` | `Color` | — | Convenience for `MarkdownStyle.Foreground` — set the body text color straight from XAML. |
| `Encoding` | `Encoding` | — | Byte-decode contract for `Stream` (UTF-8 default), read once at parse start. |
| `Style` | `MarkdownStyle` | — | The typographic style — see [Styling](/Plugin.Maui.NTokenizers/styling). |
| `ContentHeight` | `double` | — | Total content height in DIPs; `ContentHeightChanged` fires on the main thread when it grows. |

## Events

`LinkClicked` fires when a rendered link (or an image placeholder) is clicked. The control opens the URI via `Launcher` regardless — subscribe to react to clicks (analytics, an in-app browser), not to take them over.

```csharp
markdown.LinkClicked += (s, e) => _ = Launcher.OpenAsync(e.Uri);
```

## Sticky bottom

Watch `ContentHeightChanged` to follow the stream:

```csharp
markdown.ContentHeightChanged += () => scrollView.ScrollTo(markdown, animate: false, position: ScrollPosition.End);
```

## Fonts

`Font` and `MonospaceFont` are ordinary MAUI font family names — register your fonts with `ConfigureFonts` and name them on the view:

```csharp
builder.ConfigureFonts(fonts =>
{
    fonts.AddFont("Fredoka.ttf", "Fredoka");
    fonts.AddFont("FiraCode-Regular.ttf", "Fira Code");
});
```

```xml
<md:MarkdownView Font="Fredoka" MonospaceFont="Fira Code" />
```

Fonts register lazily at the first layout that needs them. An unregistered name passes through and the platform falls back silently. Changing the font mid-stream rebuilds the layout and scrolls the parent `ScrollView` to the top.

## Images

By default an image renders as a clickable placeholder — a drawn picture marker plus the label — and the click opens the URL. Opt in to real bitmaps with `DownloadImages` (HTTP(S) fetch) or an `ImageResolver` (your handler — it wins over the toggle); sizing follows the `=WxH` hint, and block images align per `ImageAlignment`. Full detail: [Images](/Plugin.Maui.NTokenizers/images).

## Interactions

- **Clicks** open links and image placeholders; the copy icon in a fenced code block's header strip copies the rendered code — mid-stream too.
- **Wide code pans**: an over-wide block pans horizontally by dragging; vertical drags keep scrolling the parent `ScrollView`. Flip `WrapCode` if you prefer wrapped code.

See also: [Code Views](/Plugin.Maui.NTokenizers/code-views) for the standalone per-language views.
