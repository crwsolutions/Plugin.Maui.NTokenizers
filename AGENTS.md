# AGENTS.md

Streaming Markdown renderer for .NET MAUI: the control renders Markdown as a token
stream arrives (AI-chat style), growing vertically inside a parent `ScrollView`.
This file is the architecture map for agents working in this repo.

## Repository layout

- `src/Plugin.Maui.NTokenizers` — the control library (`net11.0`).
- `src/Plugin.Maui.NTokenizers.ShowCase` — demo app (`net11.0-android;net11.0-ios` + `net11.0-windows` on a Windows build machine): streams
  `example_text.md` (repo root, embedded resource) through a `ChunkedStream`
  (`StreamingSimulator`) to simulate AI streaming. Registers Fira Code / JetBrains Mono
  through `ConfigureFonts` and exercises the view's `Font`/`MonospaceFont` properties
  with a toolbar toggle.
- Solution: `Plugin.Maui.NTokenizers.slnx`. Both projects reference `NTokenizers` 9.0.0.
- Console reference — the **source of truth for layout semantics**, do not modify:
  `C:\Users\colin\source\repos\crwsolutions\NTokenizers.Extensions.Spectre.Console`.
  Its `Writers/MarkdownStream.cs` + `MarkdownBlockContext` (ANSI backend) is the
  renderer this repo ports. Both backends consume the **full** `NTokenizers` markdown
  token stream with metadata — never a flattened pipeline.

## Architecture: one core, two backends

```
Stream → MarkdownTokenizer.ParseAsync (parse thread)
      → SharedCoreContext            (one per nesting level: root + child per blockquote)
      → SharedCoreWriteOp            (forward-only op stream, ISharedCoreWriter)
      → SharedCoreOpQueue            (lock + coalesced notify, one drain per batch)
      → SharedCoreSink               (main thread: frame-stack geometry, emits LayoutLine)
      → MarkdownRenderer             (paints lines, Win2D)
      → GraphicsView                 (MarkdownGraphicsView, public control)
```

Key files (all in `src/Plugin.Maui.NTokenizers`):

- `Internal/SharedCore/SharedCoreOp.cs` — the op contract: `SharedCoreOp` enum,
  `SharedCoreWriteOp` record, `ISharedCoreWriter` interface.
- `Internal/SharedCore/SharedCoreContext.cs` — one context per nesting level (port of
  the console `MarkdownBlockContext`): dispatches tokens; a blockquote is a sub-document
  handled by a child context via `BlockquoteMetadata.ParseInlinesAsync`, so the frame
  stack always reflects the active nesting and a child never messages the parent.
- `Internal/SharedCore/SharedCoreOpQueue.cs` — the MAUI backend of the contract
  (parse thread enqueues under a lock; at most one main-thread drain per batch, so the
  tokenizer throttles itself to the UI exactly like the console throttles to the ANSI
  cursor).
- `Internal/SharedCore/SharedCoreSink.cs` — the geometry sink (port of the console
  `MarkdownStream`): a forward-only line writer with a stack of left-side frames; every
  line is born with the composed prefix of all active frames; word-level greedy wrap.
- `Internal/MarkdownRenderer.cs` — paints `LayoutLine`s; the blockquote bar is derived
  from `LayoutLine.BlockquoteDepth`.
- `Internal/LayoutModels.cs` — `LayoutLine`/`TextSegment`. Note: `Microsoft.Maui.Graphics`
  has its own `LayoutLine`/`TextSegment` types — alias the internal ones.
- `MarkdownGraphicsView.cs` — the public control: owns the parse `CancellationTokenSource`,
  the full write stream (`ops`), and the layout passes. `Font`/`MonospaceFont` (string,
  empty = system default) resolve through `IFontRegistrar.GetFont(name)`; on Windows the
  resource is added to the process font table and resolved to the font's true DirectWrite
  family name (`Internal/WindowsFontLoader` — never broadcast `WM_FONTCHANGE` for it: a
  synchronous session-wide broadcast from the UI thread hangs the app while any window in
  the session does not answer). Call the public `MarkdownFontLoader.PreloadFonts` at
  startup, before the first canvas draw: DWrite caches its system font collection on
  first use. An unregistered name passes through and the platform falls back silently.
  A font change is a new layout pass plus an instant scroll of the parent
  `ScrollView` to the top.

### Layout invariants (the console model — do not break)

- Every block ends its content with exactly one line break (`FinishLine`).
- A block that follows a closed paragraph is preceded by exactly one blank line
  (the pending block break). Newline/whitespace-only `Text` tokens are block separation,
  not content: they are consumed, never written. At the root the separator's own
  whitespace never triggers the break (or the document's trailing newline would add a
  blank line at the end).
- Where the tokenizer drops newlines (it does at a blockquote's true end, the
  depth `d1 → d0` transition), the pending break still emits the blank line
  deterministically — never rely on incoming newline tokens for block separation.
- The op stream is forward-only: lines are never mutated. A resize or the first
  canvas-backed measurement is a **new layout pass** that replays the full op stream
  into a clean sink at the new width (`ops` + `Rebuild()`).
- The `Stream` setter must clear the queue **and** the op list — forgetting the op list
  makes an in-app restart render the old document under the new one.
- Mixed-font runs share one baseline: the bounding-box `DrawString` overload pins each
  run's layout-box top to y and DirectWrite places the baseline at the font's ascent,
  so a monospace family renders higher (14 px: Consolas 12.88 vs Segoe UI 15.11).
  `MarkdownRenderer.Paint` shifts monospace runs down by `bodyBaseline - monoBaseline`
  (`Internal/DWriteTextMetrics`, DWrite COM interop; 0 when unavailable → top-aligned).
  A residual ~1 px ink-top difference between the families is cap-height design, not
  misalignment.
- Monospace runs keep the font's own advances: a space is exactly one character cell —
  measured at 14 px, Consolas advances 7.70 px for both 'H' and ' ' (ratio 1.000),
  while a Segoe UI space is 3.83 px (0.386 of its character). One monospace space is
  therefore ≈ 2× a proportional space, so inline code reads looser and its spaces can
  look "doubled" next to body text — the monospace contract (terminal semantics),
  accepted 2026-12-04; not spacing drift, do not compress it.

### What is handled / not handled yet

Every `MarkdownTokenType` (NTokenizers 9, `Languages/Markdown/MarkdownTokenType.cs`)
in enum order; the ☑ are dispatched in `SharedCoreContext.WriteTokenAsync`, the rest
fall into its `default` case (skipped today):

- [x] `Text` — inline content; whitespace-only outside a paragraph is block separation
- [x] `Bold`
- [x] `Italic`
- [x] `BoldItalic`
- [ ] `Heading` (+`HeadingMetadata`)
- [x] `HorizontalRule`
- [ ] `TypographicReplacement`
- [ ] `Emphasis`
- [x] `Blockquote` — sub-document via `BlockquoteMetadata.ParseInlinesAsync` (nesting)
- [ ] `UnorderedListItem`
- [ ] `OrderedListItem`
- [ ] `ListStart`
- [ ] `ListEnd`
- [x] `CodeInline` — inline code: the raw code text (no backticks) inside a paragraph;
  plain-text style + the monospace family (`MonospaceFont`)
- [ ] `CodeBlock`
- [ ] `Table`
- [ ] `TableRow`
- [ ] `TableCell`
- [ ] `TableAlignments`
- [ ] `Link`
- [ ] `Image`
- [ ] `Emoji`
- [x] `Subscript` — smaller font (70%), positioned 2px below baseline using DWrite metrics
- [x] `Superscript` — smaller font (70%), positioned 6px above baseline using DWrite metrics
- [x] `InsertedText` — green color styling
- [x] `MarkedText` — bright yellow highlight band (#FFE600), 6px extended bottom
- [x] `Strikethrough` — grey strike line at mid-x-height using font ascent metrics
- [ ] `FootnoteReference`
- [ ] `FootnoteDefinition`
- [ ] `DefinitionTerm`
- [ ] `DefinitionDescription`
- [ ] `Abbreviation`
- [ ] `CustomContainer`
- [ ] `HtmlTag`
- [x] `ParagraphBlockStart` — paragraph state (opens the paragraph)
- [x] `ParagraphBlockEnd` — paragraph state (closes it, sets the pending break)
- [ ] `IndentedCodeBlock`

Quirks observed in the 9.0.0 stream: a fenced code block arrives as a `CodeBlock`
container with metadata (still skipped — the default case); an inline code span
arrives as a `CodeInline` with the raw code text (no backticks) inside a paragraph.
A document token dump is available from the probe project
`C:\Users\colin\.alta\scratchpad\ntokenizers-probe`
(`dotnet run -- <doc.md>` → `%TEMP\ntokenizers_stream_dump.txt`).

Adding a new block (the additive pattern the experiment proved with blockquote):

1. Dispatch its token in `SharedCoreContext.WriteTokenAsync`; a container is a
   sub-document: recurse via its metadata's `ParseInlinesAsync` into a child context.
2. If it has left-side decoration (bar, marker, gutter): extend `SharedCoreBlockKind`,
   add the op(s) in `SharedCoreOp.cs`, the frame in `SharedCoreSink`, and the apply
   case in `MarkdownGraphicsView.Apply`.
3. Match the console reference's behavior, then verify as below.

## Win2D gotchas (the MAUI `ICanvas` on Windows is Win2D, not Skia)

- Bare `DrawString(text, x, y, Left)` draws the text one `FontSize` higher than `y`;
  use the rect overload `DrawString(text, x, y, width, height, Left, Top)` to pin the
  line box top exactly at `y`.
- `ICanvas.GetStringSize` strips trailing spaces; derive the real space advance by
  difference (`"a a"` − `"aa"`) and add it back per trailing space (see
  `MarkdownGraphicsView.MeasureWidth`/`SpaceAdvance`).
- MAUI 11 `ICanvas` has `GetStringSize`, `Invalidate`, `StrokeSize`; it has no
  `MeasureString`, no `InvalidateVisual`, no `PathF.Closed`.

## Build and verify

- Build: `dotnet build src/Plugin.Maui.NTokenizers.ShowCase/Plugin.Maui.NTokenizers.ShowCase.csproj -c Debug -f net11.0-windows10.0.19041.0`
  (stop a running ShowCase first — it locks the build output). The ShowCase also
  multi-targets `net11.0-android` and `net11.0-ios` (buildable on this machine, but
  only the Windows TFM runs locally); the `Microsoft.Maui.DevFlow.Agent` package is
  Windows-TFM-only. iOS packaging/signing still requires macOS.
- The ShowCase is a GUI app: launch it manually, never block on it.
- A green build is **not** verification — verify live with the `maui-devflow` MCP
  (`maui_tree` to get fresh element IDs — they go stale after every relaunch,
  `maui_screenshot`, `maui_tap`).
- Screenshot ground truth: DevFlow screenshots are auto-scaled to 2000px, too
  compressed to reliably read the 27px blockquote indent or the second nested bar.
  For line-geometry questions, dump the sink's lines (Y / depth / ContentX / first word)
  to a `%TEMP` file with a temporary probe in the view; screenshots are for gross
  rendering checks only.

## Conventions

- Code, comments, doc comments, and commit messages in English; UI text in English.
- Layout geometry must match the console reference semantics; any difference must be a
  documented model decision, not drift.
