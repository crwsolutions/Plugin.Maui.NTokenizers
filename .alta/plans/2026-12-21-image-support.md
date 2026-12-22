---
title: Real image support for the Markdown renderer (fetch modes, sizing, alignment)
status: done
created: 2026-12-21
summary: Images render as real bitmaps when the app opts in (DownloadImages toggle or an injected resolver handler; handler wins), the default stays byte-identical to today's icon+link fallback, block images gain a Left/Center/Right alignment property, and =WxH sizes flow from the local NTokenizers 10.1.0 package.
---

# Real image support for the Markdown renderer

Today an `Image` token renders as a fallback: a drawn picture icon plus the clickable label —
the control never touches the network. After this work an image can render as the actual
bitmap: the app flips `DownloadImages = true` (the library fetches over HTTP), or injects its
own resolver (package files, auth, custom schemes — the Offside `MarkdownViewer` pattern).
The default — neither set — stays byte-identical to today, including the golden dumps.

## What changes

Three layers, in the order they fall into place.

### 1. Arrival is a replay, not a new forward-only exception

The op stream stays parse-invariant. The image op carries **facts** (URL, label, `=WxH`
sizes); the sink interprets them **at layout time** through a view-held `ImageStore` — the
`WrapCode` precedent ("the mode is interpreted at layout time, the stamped ops are
parse-invariant"). A bitmap that arrives late triggers one full replay
(`Rebuild()` + `Invalidate()` + `UpdateHeight()`) — the existing resize machinery — so
heights, cursor positions and the parent ScrollView's auto-scroll all update deterministically.
No second sanctioned-refresh exception beside the table region.

```mermaid
sequenceDiagram
  participant T as Tokenizer (parse thread)
  participant S as Sink (main thread)
  participant V as View
  participant H as Resolver / HTTP
  T->>S: WriteImage op (url, label, W?, H?)
  S->>S: store miss -> stamp placeholder facts (line = today's height)
  V->>H: scan lines after drain/replay -> EnsureLoaded(url)
  H-->>V: IImage arrives (dispatcher, generation-checked)
  V->>S: store.Set(url, image) -> Rebuild()
  S->>S: store hit -> stamp bitmap facts + display size + line height
  V->>V: Invalidate + UpdateHeight (chat auto-scroll follows)
```

### 2. The op and the store

One new op kind — `WriteImage` — added where AGENTS.md sanctions new kinds
(`SharedCoreOp.cs`, `SharedCoreSink.cs`, `CoreViewBase.Apply`/`SharedCoreOps.cs`):

```csharp
// ISharedCoreWriter (SharedCoreOpQueue + the harness OpRecorder implement it):
void WriteImage(string label, Color color, string href, int? width, int? height);
// SharedCoreWriteOp gains ImageWidth/ImageHeight (int?, from LinkMetadata.Width/Height);
// Text carries the label (alt -> title -> URL fallback, computed in the context as today),
// Href carries the URL (the existing click hit-test keeps working unchanged).
```

`SharedCoreContext`'s image case writes **one** `WriteImage` op in every mode — the mode is
layout-time knowledge, never op knowledge.

`ImageStore` (new internal file, e.g. `Internal/ImageStore.cs`, owned by `CoreViewBase`,
handed to the sink through an optional constructor parameter so the test harness is
untouched): `Enabled` (`resolver != null || DownloadImages`), a URL-keyed `IImage` cache,
`EnsureLoaded(url)` (fetch only when enabled, cached, or in flight), a parse-generation guard
(stale arrivals after a `Stream` reset are dropped), and the default downloader — HTTP(S)
only (scheme guard; `data:`/relative URLs stay the handler's job), `HttpClient` GET, decode
via MAUI 11's image pipeline (`FromBytes` format sniffing). MAUI 11 removed
`PlatformImage.FromStream`; the public decode path is `Microsoft.Maui.Graphics.Platform
.PlatformImageLoadingService` — direct under `#if ANDROID`, resolved at runtime on the
neutral `net11.0` TFM (the class lives in the platform assembly only; best-effort try/catch,
house style — failure degrades to the placeholder).

### 3. Sink stamping, sizing, alignment

`SharedCoreSink.WriteImage` branches on the store:

- **Disabled** → replays today's two writes (`WriteIcon(Picture)` + `Write(label)`) — the
  default stays byte-identical (goldens prove it).
- **Enabled, store miss** → one image segment carrying placeholder facts; the renderer draws
  icon + label as today's unit.
- **Enabled, store hit** → the segment carries the resolved bitmap; the sink computes the
  display size (points) and grows the line height:

| `=WxH` metadata | display rule (Offside viewer semantics) |
| --- | --- |
| both sides | contain-fit into the W×H box, aspect preserved |
| one side | that side fixed, the other follows the bitmap's aspect |
| none | fit available width, never upscale |

At `EndLine`, a line whose only segments are the image (+ whitespace-only) is a **block
image**: `MarkdownStyle.ImageAlignment` (new enum `MarkdownImageAlignment`:
Left/Center/Right, default Left) offsets the segment inside the frame's content box
(`ContentX`..`ContentX + available`). Right is single-line right alignment — **no float
semantics** (accepted limitation: no text flows beside a block image). Inline images never
align; they wrap like the icon does today.

`MarkdownRenderer.DrawTextSegment` draws the segment: resolved → `canvas.DrawImage`;
placeholder → icon + label. `DrawLinkUnderlines` skips image segments (a resolved bitmap is
never underlined; the placeholder label keeps its underline via the draw path). Hit-testing
needs no change — the segment's `Href` already rides the existing walk.

### Public API (minimal, on `MarkdownView`)

```csharp
public Func<string, Task<IImage?>>? ImageResolver { get; set; } // handler wins over the toggle
public bool DownloadImages { get; set; }                        // bindable, default false
public MarkdownImageAlignment ImageAlignment { get; set; }      // bindable -> Style write-through (WrapCode pattern)
```

`MarkdownStyle.ImageAlignment` is the one new style property (layout policy, like `WrapCode`);
the fetch mode is view/store-level, not style. Failure of a resolver or the default download
is silent — the placeholder stands (house taste: `Clipboard`, `Launcher`). The cache is
URL-keyed and cleared per parse (a new `Stream` starts clean, like the Offside viewer).

## Steps

- [x] 1. Bump `NTokenizers` to `10.1.0-local.1` in `src/Plugin.Maui.NTokenizers/Plugin.Maui.NTokenizers.csproj` (the local package with `LinkMetadata.Width/Height`); build and run the tests — the golden dumps must be unchanged (no golden input carries an `=WxH` suffix; any diff is a stream change to review).
- [x] 2. Add the `WriteImage` op kind: `SharedCoreOp` enum + `SharedCoreWriteOp.ImageWidth/ImageHeight`, `ISharedCoreWriter.WriteImage`, `SharedCoreOpQueue`, the harness `OpRecorder`, `SharedCoreOps.Apply`, and the one-call rewrite of `SharedCoreContext`'s image case (label fallback unchanged). Goldens still green (the sink does not consume the op yet — stub it to today's icon+label writes).
- [x] 3. Add `Internal/ImageStore.cs` (enabled flag, resolver, URL-keyed cache, `EnsureLoaded`, generation guard, default HTTP downloader with scheme guard + `PlatformImageLoadingService` decode: `#if ANDROID` direct, neutral-TFM runtime resolution). Wire it into `CoreViewBase` (sink constructor gains the optional parameter) and add the `MarkdownView` properties (`ImageResolver`, `DownloadImages` bindable) feeding it.
- [x] 4. Sink stamping: `WriteImage` branches on the store (disabled → today's writes, byte-identical; hit → resolved facts + sizing rule + grown line height; miss → placeholder facts). Block detection + `ImageAlignment` offset at `EndLine`. Add `MarkdownImageAlignment` + `MarkdownStyle.ImageAlignment` + the `MarkdownView.ImageAlignment` bindable write-through (replay on change, like `WrapCode`).
- [x] 5. Renderer: image-segment drawing in `DrawTextSegment` (resolved → `DrawImage` at the stamped size, vertically centered in the line box; placeholder → icon + label); skip image segments in `DrawLinkUnderlines`.
- [x] 6. Fetch orchestration in `CoreViewBase`: after `DrainAndApply` and `Rebuild`, scan the lines for unresolved image segments → `EnsureLoaded`; on arrival (generation-checked, dispatcher) → `Rebuild()` + `Invalidate()` + `UpdateHeight()`. `ClearOps` bumps the generation.
- [x] 7. Tests: keep the goldens green; add image tests (op facts, sizing rule per metadata combination, alignment stamping in a quote/list frame, disabled-mode byte-identity, replay determinism with a seeded store) following the `SegmentFactsTests`/`ReplayTests` patterns.
- [x] 8. Demo: add `=WxH` + block/inline image cases to `example_text.md` (regenerate goldens: `NTOKENIZERS_REGOLDEN=1`), and to the ShowCase Styling page a `DownloadImages` switch, an `ImageAlignment` picker, and a package-file resolver demo (a handler that loads `Resources/Images/dotnet_bot.png` from the app resources — the Offside `MarkdownViewer` use case).
- [x] 9. Docs: rewrite the "Image rendering" section + op list + token-coverage note (`=WxH`) in `AGENTS.md`; update the images paragraph in `README.md` and `docs/markdown.md`.

## How it is verified

- [x] `dotnet build src/Plugin.Maui.NTokenizers/Plugin.Maui.NTokenizers.csproj` for both TFMs, plus the ShowCase and AiChat Windows builds.
- [x] `dotnet test tests/Plugin.Maui.NTokenizers.Tests` — goldens unchanged (steps 1–2), new image tests green.
- [x] Live via maui-devflow (ShowCase, Windows): default mode renders the icon+label fallback exactly as before (screenshot evidence); the resolver renders `dotnet_bot.png` bitmaps with the `=WxH` sizing (60×40 inline contain-fit, 240×120 block) and wins over the toggle (DownloadImages on → stable height, no crash on the 404'ing example.com URLs); alignment Right moves the block image to the content-box edge, inline images stay put. Two fixes fell out of the live run: `MarkdownView.ImageResolver`'s setter now replays like the toggle (a late set previously never re-interpreted the ops), and the demo resolver reads `dotnet_bot.png` as an explicit `EmbeddedResource` (`OpenAppPackageFileAsync` has no package identity in unpackaged Windows).
- [ ] Device check (Android): the no-upscale rule compares like units — if `IImage.Width/Height` reports pixels there, density-normalise against `DeviceDisplay.MainDisplayInfo.Density` (the Offside viewer did exactly this).

## Decisions

| Decision | Choice | Why |
| --- | --- | --- |
| Arrival mechanism | Full replay (`Rebuild`), no new op-stream exception | Ops stay parse-invariant; the `WrapCode` precedent; heights/scroll update through the existing machinery |
| Default mode | Sink branches on the store → today's icon+label writes | Colin's "default = as now" promise, proven by the goldens |
| Precedence | Handler wins over `DownloadImages` | An explicit instrument beats a default toggle; agreed in brainstorm |
| Alignment scope | Block images only (line = image + whitespace), resolved only, inside the frame box | The user's "het plaatje los staat als block"; no float semantics (accepted) |
| Decode on the neutral TFM | Runtime-resolve `PlatformImageLoadingService` (`#if ANDROID` direct) | MAUI 11 made it platform-assembly-only; the library has no windows TFM |
| Failure behavior | Silent → placeholder stands | House taste (Clipboard, Launcher failures are silent) |
| Cache lifetime | Cleared per parse (a new `Stream` starts clean) | Colin's review answer; matches the Offside viewer |
| Images in table cells | Placeholder only, never fetched | Cell content rides the region slot; fetching inside cells is out of scope |
| Property names | `ImageResolver` / `DownloadImages` / `ImageAlignment` | Confirmed in review round 2 |
| Decode strategy | Runtime-resolved `PlatformImageLoadingService` on the neutral TFM | Review approved the plan as written (round 2) |

## Risks

- `IImage` size units differ per platform (Android pixels vs Windows DIP-ish) — the no-upscale rule may sit off on one platform; the device-check step bounds it to a density divide.
- The NTokenizers bump is a **local** prerelease (`10.1.0-local.1`) — other machines need it in their cache/feed until it ships upstream.
- The runtime-resolved decode is best-effort: if the platform assembly changes shape, the default download silently stops fetching (placeholder stands) — loud enough for a library?
- Animated GIFs render as their first frame only (decode-level limitation).

## Out of scope

- Float semantics / text flowing beside a block image.
- Per-image alignment or size syntax beyond `=WxH` (resolver-level policy stays the app's).
- `data:`-URI and relative-path fetching in the default downloader (handler territory).
- Image disposal/lifetime management, downscaling of huge bitmaps, dark theme.
- AiChat app changes (it keeps the default mode).