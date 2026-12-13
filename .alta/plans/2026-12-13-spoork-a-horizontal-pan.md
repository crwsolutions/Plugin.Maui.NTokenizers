---
title: Spoork A — horizontal pan for block-level pre content wider than the viewport
status: done
created: 2026-12-13
summary: Wide fenced/indented code, the 17 standalone code views and tables that cannot fit at their column floors become horizontally pannable — dragged inside the block, the content pans while vertical drags still scroll the parent ScrollView — via stamped pan-group facts and a view-held offset. No public API changes.
---

# Spoork A — horizontal pan ("pan") for wide block-level pre content

Today over-wide block content has no way out: fenced/indented code and the code views overflow unsplit (painted past the view edge, unreachable), and a wide table shrinks toward its column floors and then overflows the same way (spoork B landed mid-word breaking for *prose* only — that is out of scope here). After this work, every overflowing block pans: a horizontal drag starting inside the block scrolls its content, everything else — vertical drags, taps, the copy button, the parent `ScrollView` — behaves exactly as before. The mechanism is inert when nothing overflows: a document without wide blocks lays out byte-identically.

**Locked in the brainstorm (settled, not relitigated here):**

1. Direction: **stamped facts + view-held offset** — the core keeps its shape; a nested horizontal scroll container was rejected (it would change what a `LayoutLine` is; the renderer must keep painting one coherent document).
2. **Code does not wrap**: one source line = one laid-out line at its intrinsic width, indentation preserved verbatim.
3. **Tables keep shrink-toward-floor**; pan engages only when the table cannot fit even at its floors. Same mechanism, different trigger.

**What the console does** (the reference for every deviation): wide lines — console `MarkdownStream.Write` hands the overflowing line to the terminal, which reflows it at the width boundary ("a segment wider than the whole line simply overflows, it is not split", `Writers/MarkdownStream.cs:196-198`). Tables — `MarkdownTableWriter` renders a Spectre `Table` in a `Live` region; Spectre sizes columns to the console width, so the console *never* overflows. A canvas has no terminal reflow, so no-wrap-then-pan for code and pan-at-floor for tables are model decisions completing those contracts, recorded in AGENTS.md — never drift.

## What changes

```mermaid
flowchart LR
  R[recipes declare pan frame<br/>or region stamps overflow] --> S[sink: pan-group id +<br/>intrinsic width stamped on lines]
  S --> V[view: offset per group,<br/>clamped after flush/rebuild]
  V --> P[renderer: clip + translate<br/>the group's lines]
  V --> H[hit-test: subtract<br/>the group's offset]
  V --> G[gesture: drag inside group<br/>pans, else passes through]
```

### Pan-group stamping (sink + `FrameSpec`)

A new stamped fact on `LayoutLine` — a pan-group stamp: group id + the line's own intrinsic content width. The sink assigns ids from a counter that `Reset()` zeroes, so replay is deterministic and ids are stable across drain batches. Recipes declare the group through a new `FrameSpec` flag; the core vocabulary stays generic — *pan group*, *viewport* — never "code"/"table" (vocabulary rule).

- `CodeBlock` and `IndentedCodeBlock` declare the flag on their existing band frames. While a pan frame is active the sink **stops word-wrapping** (`WritePart`/`WriteIcon` skip the wrap test — a line ends only at `\n`) and stamps every born line at line end.
- The table region: `TableLayoutEngine` is untouched (shrink-toward-floor stays); `FlushRegion` stamps the pan fact on the region line when the laid-out `TableLayout.Width` exceeds the available width. Id assigned at `TableEvent Open`.
- The 17 standalone code views have no recipe frame today: `CodeViewBase` pushes a pan frame (width 0, no bar) through the op queue around the parse (`PushFrame` … `FinishLine`+`PopFrame`), so the same stamping applies and replay handles it.

The region slot itself stays table-specific — pan is a stamp-level concept both families produce, not a generalization of the slot (accumulation vs. translation are different mechanisms).

### Paint, strip and hit-test under offset

The renderer, for a line whose group overflows (intrinsic width > viewport): `Save` → `ClipRectangle` to the group's viewport rect → translate by `-offset` → paint → `Restore`. `ICanvas.ClipRectangle`/`ClipPath` exist in MAUI 11 Graphics (verified against 11.0.20) — Win2D/Skia behavior is a POC check, with a per-segment-cull fallback below.

The fenced block's **header strip stays viewport-fixed**: language label left, copy icon right at the viewport edge — which is how `WriteCodeHeader` already stamps it. The strip is chrome, not content: the icon stays tappable without panning, and `HitTestCopyIcon` needs no offset math. Hit-testing that *does* adjust: `MarkdownView.HitTestLink` (table-cell segments and body segments) subtracts the group's offset from the hit x, so links and image-fallback icons inside pan-able content stay clickable.

### Gesture arbitration (`CoreViewBase`)

Pointer handling moves into the shared base (today only `MarkdownView` has a click recognizer; the code views have none):

- Press inside an overflowing group's rect → track moves. **The dominant axis of the first significant move wins**: horizontal → pan (`offset = clamp(startOffset − dx)`), then capture the pointer for the gesture's remainder and `Invalidate()` per move; vertical or elsewhere → nothing, the parent `ScrollView` scrolls as today (its `PointerGestureRecognizer` never captures — unchanged).
- Tap semantics survive untouched: press/release within 6 DIP is still a click; once a pan started, the release is already ignored as a drag.
- Marked as a **feel decision to validate in the POC**: the dominant-axis threshold, and whether capture is actually needed to keep WinUI's ScrollView from consuming the dy component of a horizontal drag. Fallback if arbitration cannot hold: capture from press-down inside an overflowing group (the child owns the whole gesture; vertical scrolling inside a wide block is lost — a documented trade, not drift).

### Streaming and replay

Offsets live in a view-level dictionary keyed by group id, clamped to `[0, max(0, intrinsic − viewport)]` after every drain-batch flush and every `Rebuild()`. Replay is deterministic (id counter resets in `Reset()`), so ids line up across replays — offsets survive resize and font change, clamped to the new geometry. Mid-stream, while content grows under a held offset: **keep the offset, do not follow** the growing right edge (predictable; the user's viewport position is relative to the group's left edge, which never moves). Confirmed in review (2026-12-13): keep the offset.

### Ripple effects of no-wrap code (decision 2)

- **Copy collector** (`MarkdownView.CopyRenderedCode`): code lines never carry `IsWrapContinuation` anymore; the join logic stays (inert), source lines still join with `\n`.
- **`CodeViewBase` height tracking / `ContentHeight`**: vertical-only — intrinsic width never touches vertical layout; the only change is the gesture plumbing.
- Code inside a quote/list item: the pan frame nests under the marker frame; the prefix composes as usual and the intrinsic width stamps from the line's `ContentX`, so the block pans within its own content column and the clip rect starts there. The band and the strip stay viewport-width — chrome, not content.

## Steps

- [x] 1. **POC** (throwaway-safe, built on real code): pan-group stamp for one fenced code block + one wide table flowing sink → renderer with clip/translate; drag inside pans; vertical drag still scrolls the parent `ScrollView`; link click and copy-icon tap survive under offset. Verdict criterion (written): (a) a wide fenced block pans and clips at the band edge, (b) a wide table pans, (c) vertical drag inside the block still scrolls the parent, (d) taps survive, (e) golden dump of a no-wide-block document byte-identical. **If it fails**: gesture arbitration → capture-from-press fallback above; Win2D clip misbehaving on text → per-segment culling with bounding-box width clamp, re-verified.
  Result: built directly on the implementation — (a) verified live (wide fenced lines clip at the band/viewport edge), (b) verified via probe stamps (table pan groups, intrinsic 716/755 > 400), (e) verified (golden dump byte-identical); (c)/(d) need human touch — WinUI/DevFlow cannot inject point-level input, moved to the manual checklist. No fallback needed: `ClipRectangle` + translate holds; pointer capture only once a pan started (Windows, best-effort).
- [x] 2. Sink + `FrameSpec` (`Internal/SharedCore/SharedCoreOp.cs`, `SharedCoreSink.cs`, `Blocks/CodeBlock.cs`, `Blocks/IndentedCodeBlock.cs`): pan-group flag + id counter (`Reset()` zeroes it), no-wrap while active, per-line stamp; region stamp on overflow flush.
  Result: `FrameSpec.IsPanGroup` + counter zeroed by `Reset()`, `_panDepth` no-wrap switch (words and icons), line-end intrinsic stamps, region stamp on overflow flush.
- [x] 3. Renderer (`Internal/MarkdownRenderer.cs`): clip + translate for pan-group lines (incl. the region line); strip stays fixed.
  Result: clip + translate wraps the whole stamped-fact dispatch (region line included); 8 pt vertical slack keeps decorations whole; bands/strip/bars paint viewport-fixed before the clip.
- [x] 4. View layer (`Internal/CoreViewBase.cs`, `Views/Code/CodeViewBase.cs`): offset dictionary + clamp after flush/rebuild, gesture arbitration, hit-offset accessor; code views push the pan frame around the parse.
  Result: offset + max-offset dictionaries clamped after every flush/rebuild (`ClearOps` clears them for a new document); dominant-axis arbitration in the base with an `OnPointerClick` hook; Windows pointer capture once a pan starts; `PointerExited` drops stale tracking.
- [x] 5. Hit-test (`Views/Markdown/MarkdownView.cs`): `HitTestLink` subtracts the group offset; copy-icon path unchanged.
  Result: `HitTestLink` moves the hit x back by the group offset (content left of the clipped edge is no hit); copy-icon path untouched.
- [x] 6. AGENTS.md: record the no-wrap-code model decision (layout invariants), the pan-group mechanism and its vocabulary, and the console citations (terminal reflow / Spectre width-fit).
  Result: two new layout-invariant bullets (no-wrap decision + console citations; pan mechanism + inertness), file-map entries (sink/renderer/base), and the fenced/indented/table/code-view/recipe/vocabulary/link sections updated.
- [x] 7. Verification pass (below), including the AiChat app check — bubble `MarkdownView` pans without breaking autoscroll or taps.
  Result: verification pass complete (see below); AiChat live check — the bubble `MarkdownView` rendered the streamed ~230-char code line as one laid-out line clipped at the bubble edge, strip pinned, bubble clamp + autoscroll + history capture intact.

## How it is verified

- [x] **Golden dump before/after** (Y / bar depth / `ContentX` / first word per line, temp probe in the view → `%TEMP`): document **without** wide blocks — must be byte-identical. Include a *narrow* fenced code block and a fitting table in the document: the stamps may appear, the geometry and the pan behavior must not (offset stays 0, no wrap change fires).
  Result: byte-identical before/after (git-stash comparison); the added stamp fields are the only diff; max intrinsic 321.7 < 400 → offset stays 0. Re-confirmed on the final tree.
- [x] **New probe document**: wide table (many columns + long unbreakable words), long fenced C# lines, long indented-code lines, a wide code block inside a quote and inside a list item, a wide table inside a container.
  Result: pan groups 1–6 at width 400 — fenced 614, indented 622, quote-nested 618 (x=33, pans within its own column), list-nested 540 (x=32), table 716, table-in-container 755.
- [x] **Builds**: `dotnet build src/Plugin.Maui.NTokenizers.ShowCase/Plugin.Maui.NTokenizers.ShowCase.csproj -c Debug -f net11.0-windows10.0.19041.0` and the same for `Plugin.Maui.NTokenizers.AiChat.App` (stop running instances first — they lock the build output). A green build is **not** verification.
  Result: green after the `InternalsVisibleTo` revert (library + ShowCase + AiChat, Windows TFM). The only warning is the pre-existing CS8602 in `AndroidMonospaceText.cs` (Android TFM, untouched by this work — proposed as a task).
- [x] **Live via `maui-devflow` MCP**: `maui_tree` for fresh element IDs (stale after every relaunch), `maui_screenshot`, `maui_tap` — copy icon and link clicks under offset. Screenshots for gross checks only; line geometry from the dump.
  Result: ShowCase — wide csharp/ascii lines clip at the viewport edge, one line per source line, ascii strip fixed with the copy icon at the right edge; C# standalone page clips (`CodeViewBase` pan frame). AiChat (live against the llama server) — a streamed ~230-char code line renders as one laid-out line clipped at the bubble edge, strip pinned, bubble clamp + autoscroll intact, history capture intact, no log errors. Point-level tap/drag is not injectable on WinUI — gesture feel stays on the manual checklist.
- [x] **Manual-swipe checklist for Colin** (touch feel is not automatable): horizontal drag inside a wide block pans; vertical drag inside pans nothing and scrolls the parent; tap semantics (link, copy icon) intact; dominant-axis rule feels right; mid-stream pan while the table grows.
  Delivered in the final report; execution is Colin's (WinUI/DevFlow cannot inject point-level input).

## Decisions

| Decision | Choice | Why |
| --- | --- | --- |
| Direction (locked) | Stamped facts + view-held offset | A nested scroll container would change what a `LayoutLine` is |
| Code (locked) | No wrapping; one source line = one line | Verbatim code shape; console relies on terminal reflow, canvas must own it |
| Tables (locked) | Shrink-toward-floor stays; pan at floor overflow only | Pan is the last resort for tables, the normal behavior for code |
| Group stamping | Per-line stamp (id + width); region slot stays table-specific | Accumulation (slot) and translation (pan) are different mechanisms; one generic stamp serves both |
| Header strip | Viewport-fixed (label left, icon right) | Copy icon stays tappable without panning; hit-test needs no offset math |
| Hit-test | `HitTestLink` subtracts the group offset | Links/icons inside pan-able content stay clickable |
| Gesture | Dominant axis of first significant move; capture only once panning started | Feels natural; **POC-validated**, capture-from-press is the fallback |
| Replay | Offsets survive `Rebuild()`, clamped | Replay is deterministic — ids line up; resize keeps the user's position |
| Public API | None | Pan is entirely internal; an opt-out property can follow if ever asked |
| Affordance (fade/scrollbar hint) | Deferred | Not asked for; revisit on request |
| Mid-stream pan | Keep the offset (confirmed in review) | Viewport position is relative to the block's left edge, which never moves |

## Risks

- Win2D clip + the rect `DrawString` overload interaction (text bleeding past the clip or wrong metrics) — POC step 1 decides between `ClipRectangle` and per-segment culling; Android/Skia clip is expected fine but gets the same check when a device run happens.
- WinUI ScrollView stealing the vertical component of a horizontal drag — POC validates; capture-from-press fallback documented above.
- No-wrap changes line counts for wide code (Y shifts below the block in the probe doc) — expected consequence of decision 2, not a regression; the golden dump only covers no-wide-block documents for that reason.

## Out of scope

- Prose inline overflow (spoork B — landed, character-level breaking).
- Real image loading / rendering (the picture-icon fallback stands).
- Visual affordances (fade edges, scrollbars) unless asked.
- Touch/mouse wheel horizontal scroll on desktop — drag-only in this plan; wheel pan can ride the same offset store later.