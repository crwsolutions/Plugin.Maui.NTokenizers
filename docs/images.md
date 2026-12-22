---
layout: default
title: "Images"
---

# Images

`MarkdownView` renders images as honest, clickable placeholders by default — a drawn picture marker plus the label (alt → title → URL fallback), with the URL on the click target. Opt in to real bitmaps and the control fetches or delegates; a failed fetch degrades silently back to the placeholder.

## Fetch modes

| Mode | How | When |
|------|-----|------|
| Default (off) | No fetch — the icon+label fallback pair | The default: `DownloadImages = false` and no `ImageResolver` |
| `DownloadImages = true` | The control fetches HTTP(S) URLs itself | Public URLs; `data:` and relative URLs stay the resolver's job |
| `ImageResolver` | Your handler returns the bitmap for any URL | Package files, authenticated feeds, custom schemes |

**The handler wins over the toggle**: when `ImageResolver` is set, it serves every URL and the download toggle stays idle. Setting the resolver after the parse re-interprets the recorded images (a layout replay) and starts the fetches the new mode enables.

```csharp
markdown.DownloadImages = true;                          // fetch HTTP(S) yourself
markdown.ImageResolver = url => LoadMyImageAsync(url);   // or your handler — it wins
```

## Sizing

The `=WxH` markdown hint — and its one-sided forms — sizes a resolved bitmap:

| Hint | Rule |
|------|------|
| `=WxH` | Contain-fit into the W×H box, aspect preserved |
| `=Wx`  | Width fixed, height follows the aspect |
| `=xH`  | Height fixed, width follows the aspect |
| none   | Fit the available width, never upscale |

## Block vs inline

- **Block image** — one standing alone on its line (plus whitespace): aligns per `ImageAlignment` (Left/Center/Right, default Left) inside the frame's content box. Quotes and list items keep their frame geometry; the image offsets within it.
- **Inline image** — wraps like a word, never aligns; the line grows to carry it.

Right alignment is single-line — no float semantics: text does not flow beside a block image.

## Placeholder semantics

While a fetch is in flight — and forever after a failure — the image renders as the placeholder: the picture marker plus the label, underlined like a link; the click opens the URL. Failures are silent everywhere: a failed download, an undecodable bitmap, a resolver returning `null`.

**Table cells never fetch**: cell content rides the table region, and an image inside an open table always renders the fallback pair.

## Cache

The bitmap cache is URL-keyed and cleared per parse — assigning a new `Stream`/`Text` starts clean, and one fetch per URL is in flight at a time.

## Demos

The ShowCase app carries two pages for this matrix: **Images Auto** (`DownloadImages` on, real HTTPS URLs — the placeholder→bitmap flip) and **Images Handler** (a resolver serving the embedded `dotnet_bot.png`, one URL resolving to `null` for the silent-degradation case). Both pages carry the Left/Center/Right alignment radios.

See also: [MarkdownView](/Plugin.Maui.NTokenizers/markdown) · [Styling](/Plugin.Maui.NTokenizers/styling).