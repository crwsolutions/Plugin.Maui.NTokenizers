# AGENTS.md

Streaming Markdown renderer for .NET MAUI: the control renders Markdown as a token
stream arrives (AI-chat style), growing vertically inside a parent `ScrollView`.
This file is the architecture map for agents working in this repo.

## Repository layout

- `src/Plugin.Maui.NTokenizers` — the control library (`net11.0;net11.0-android`; the Android TFM
  carries the native system-monospace path, see the layout invariants below). Public surface:
  `Views/Markdown/` (`MarkdownView`, `MarkdownStyle`, `CustomContainerPalette`,
  `MarkdownImageAlignment`, `LinkClickedEventArgs`) and `Views/Code/` (`CodePalette`, `CodeStyles`,
  `CodeViewBase`, plus one `<Lang>/` folder per language holding the view + style,
  ×17). All namespaces stay `Plugin.Maui.NTokenizers`; the shared `GraphicsView`
  plumbing lives in `Internal/CoreViewBase.cs`.
- `src/Plugin.Maui.NTokenizers.ShowCase` — demo app (`net11.0-android;net11.0-ios` + `net11.0-windows` on a Windows build machine): streams
  `example_text.md` (repo root, embedded resource) through a `ChunkedStream`
  (`StreamingSimulator`) to simulate AI streaming. Registers Fredoka and Fira Code
  through `ConfigureFonts`. Home/Streaming/Styling pages, the two image-mode pages
  (`ImagesAutoPage` — `DownloadImages` on, real HTTPS URLs, placeholder→bitmap flip;
  `ImagesHandlerPage` — a resolver serving the embedded `dotnet_bot.png` for every URL,
  one URL resolving to null for the silent-degradation case; both carry a Left/Center/Right
  alignment radio row), 17 per-language code pages, and
  the C# Streaming / C# Styling demo pages (listed under C# in the flyout — `CSharpView`
  over the shared C# source sample in `CSharpSample.cs`: streamed through the chunk pump
  / rendered statically with `MonospaceFont="Fira Code"`). Every page is XAML + MVVM
  (`Pages/<Lang>Page.xaml` + code-behind, sample source in
  `ViewModels/<Lang>PageViewModel.cs` — the HTML sample carries `<style>`/`<script>` so
  the nested sub-parse is exercised); all view models are registered in `MauiProgram.cs`
  and each page loads its sample from `OnNavigatedTo`.
- `src/Plugin.Maui.NTokenizers.AiChat.App` — the streaming AI chat demo app (same TFM set as the
  ShowCase): one MVVM chat page that talks to a local llama.cpp server **directly** —
  `MauiProgram.cs` registers a Microsoft.Extensions.AI chat client over the OpenAI SDK
  (endpoint + model id + dummy key live there; the Android manifest allows plain HTTP via
  `usesCleartextTraffic`). `ChatService.StreamAsync` pumps the model's streamed text into a
  `Pipe` and returns it as a `Stream` once the first chunk lands; a send adds a user bubble and
  a pending assistant bubble (`ChatBubbleViewModel`), and the assistant bubble assigns the
  stream to its templated `MarkdownView` — the control renders it and captures the source,
  which it hands back as a plain bindable string (`CapturedSource`) that becomes the bubble's
  `Content` (the template binds it `OneWayToSource`; the string's arrival is the completion
  signal): the raw markdown is both the rendered answer and the conversation's next-turn
  history (no buffer in between). Presentation
  policy lives in `ChatPage` (follow-the-stream autoscroll, `BubbleTemplateSelector`,
  `TypingDots` placeholder — the views size themselves to their content, no clamps);
  `MauiProgram` carries the
  platform handler mappings (Windows Enter/Shift+Enter send via `ChatEditor.SendRequested`,
  Android focus-underline tint fix). Themed green (#2E803E) via CommunityToolkit.Maui.
- Solution: `Plugin.Maui.NTokenizers.slnx` — the library plus both apps. The library references
  `NTokenizers`; both apps reference
  the library project.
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
      → CoreViewBase/GraphicsView    (MarkdownView + the 17 code views)
```

Key files (all in `src/Plugin.Maui.NTokenizers`):

- `Internal/SharedCore/SharedCoreOp.cs` — the op contract: `SharedCoreOp` enum,
  `SharedCoreWriteOp` record, `ISharedCoreWriter` interface.
- `Internal/SharedCore/SharedCoreContext.cs` — one context per nesting level (port of
  the console `MarkdownBlockContext`): dispatches tokens through one-line delegations to
  block recipes (see "Block recipes" below); it owns the paragraph/separation state and,
  when its recipe declared a `FrameSpec`, pushes that frame on open and pops it on
  `Commit`. It carries no block-specific branching.
- `Internal/SharedCore/Blocks/QuoteBlock.cs` — the blockquote block recipe: the
  sub-document dispatch (child context via `CreateChild` + `ParseInlinesAsync`), the
  frame declaration computed from `MarkdownStyle`, and the commit. Every heavy block
  family gets its own file here.
- `Internal/SharedCore/Blocks/ListBlock.cs` — the list block recipe: the same frame-family
  shape with a marker gutter instead of a bar (`FrameSpec.Marker`, `ContributesBarLevel = false`),
  per-item sub-document dispatch, and the nested-list continuation its item wrapper owns.
- `Internal/SharedCore/SharedCoreOpQueue.cs` — the MAUI backend of the contract
  (parse thread enqueues under a lock; at most one main-thread drain per batch, so the
  tokenizer throttles itself to the UI exactly like the console throttles to the ANSI
  cursor).
- `Internal/SharedCore/SharedCoreSink.cs` — the geometry sink (port of the console
  `MarkdownStream`): a forward-only line writer with a stack of left-side frames; every
  line is born with the composed prefix of all active frames; a marker frame stamps its
  marker text on its first line (`LayoutLine.Markers`); word-level greedy wrap, with a
  character-level break for over-wide prose words — under a pan frame (`FrameSpec.IsPanGroup`)
  the sink does not wrap at all and stamps the pan-group facts (`LayoutLine.PanGroupId` +
  `PanIntrinsicWidth`); a table region line stamps the same facts when the laid-out table
  overflows.
- `Internal/MarkdownRenderer.cs` — paints `LayoutLine`s; the frame bar is derived from
  `LayoutLine.BarDepth` (the stamped count of active bar-contributing frames) and the
  background band from `LayoutLine.Bands` (the stamped band frames: left edge + colors);
  icon segments paint as vector geometry, link underlines as one continuous run per line.
  A pan-group line clips to the group's viewport and translates by minus the view-held
  offset (bands, header strips and bars stay viewport-fixed — chrome).
- `Internal/LayoutModels.cs` — `LayoutLine`/`TextSegment`. Note: `Microsoft.Maui.Graphics`
  has its own `LayoutLine`/`TextSegment` types — alias the internal ones.
- `Internal/ImageStore.cs` — the view-held image store: the layout-time source of truth for
  how an image renders (disabled / placeholder / resolved). `Enabled` (resolver or
  `DownloadImages`), the URL-keyed `IImage` cache (cleared per parse), `EnsureLoaded`
  (one fetch per URL), the parse-generation guard (stale arrivals after a `Stream` reset
  are dropped), and the default HTTP(S) downloader — the platform loader decodes
  (`IImageLoadingService.FromStream`: `PlatformImageLoadingService` direct on Android,
  runtime-resolved on the neutral TFM; best-effort — failure degrades to the placeholder).
- `Internal/CoreViewBase.cs` — the shared `GraphicsView` plumbing (ops list, queue,
  sink, renderer, drawable, canvas-ready rebuild, measure/space-advance, font
  resolution, height tracking, `ContentHeight`, pointer-gesture arbitration — click
  hit-tests and the horizontal pan of overflowing pan groups: one view-held offset per
  group, clamped after every flush/rebuild), the image fetch orchestration (after every
  drain batch and replay: scan the lines for unresolved image segments →
  `ImageStore.EnsureLoaded`; an arrival replays — `Rebuild()` + `Invalidate()`),
  extracted from `MarkdownView` so the code views share one host. It also carries the bindables shared by both view
  families: `WrapCode` and `Foreground` — the convenience write-through to
  `MarkdownStyle.Foreground` (a XAML `Foreground="White"` instead of a code-behind
  `Style` assignment; captured at write time like every token color) — and
  `Encoding` (the parse's byte-decode contract for `Stream`, UTF-8 default; read
  once at parse start, the string conveniences `Text`/`Source` always round-trip
  through UTF-8). Public only
  because C# does not let a public derived class extend an internal base; the
  `Internal` namespace marks it non-API.
- `Views/Markdown/MarkdownView.cs` — the public control: owns the parse `CancellationTokenSource`,
  the full write stream (`ops`), and the layout passes. The parse is NTokenizers'
  recording entry point (`ParseAndReturnSourceAsync`): it captures the source verbatim
  and hands the outcome over as plain bindable strings when the parse ends —
  `CapturedSource` at EOF, `CaptureError` on a fault (a cancelled parse reports
  nothing) — so a consumer that needs the markdown text (the AI chat's history entry)
  takes it through a `OneWayToSource` binding instead of buffering the stream beside
  the control; the string's arrival is the completion signal, nothing is awaited, and
  the render path never reads the captured text. A new parse resets both to null.
  `IsStreaming` flips false when the parse task completes. `Font`/`MonospaceFont` (string,
  empty = system default) resolve through `IFontRegistrar.GetFont(name)`; on Windows the
  resource is added to the process font table and resolved to the font's true DirectWrite
  family name (`Internal/WindowsFontLoader` — never broadcast `WM_FONTCHANGE` for it: a
  synchronous session-wide broadcast from the UI thread hangs the app while any window in
  the session does not answer). Fonts register lazily at the first layout that needs
  them — no startup preload step. An unregistered name passes through and the platform
  falls back silently.
  A font change is a new layout pass plus an instant scroll of the parent
  `ScrollView` to the top.

### Layout invariants (the console model — do not break)

- Every block ends its content with exactly one line break (`FinishLine`).
- A block that follows a closed paragraph is preceded by exactly one blank line
  (the pending block break). Under the tokenizer's block-separator whitespace contract
  every input line ending reaches the stream exactly once as whitespace-only `Text`
  right after the tokens of the line it ends — no block parser eats it, blank-line
  counts are never collapsed, `\r\n` normalizes to `\n`, and end of stream is not
  special. A box renderer does not write separators: whitespace-only `Text` is consumed
  everywhere (the contract's single consumer rule), the pending break waits for the next
  content token or is dropped at `Commit` (so the document's trailing newline never adds
  a blank line at the end), and every recipe sets the separation it needs itself — the
  blank line comes from the pending break, deterministically, never from incoming
  whitespace.
- A marker frame (list item) contributes its marker text on the item's first line and
  gutter whitespace of the same width on continuation lines (console: `PushItem`);
  markers contribute no bar level. The gutter is a **fixed cell** — the measured width
  of the body font's widest two-digit number cell plus one measured space of gap — so
  every item's content starts at the same column whatever its marker (bullet, `1.`,
  `22)`). Beyond two digits (100+) the text shifts by design. This fixed cell is a
  model decision beyond the console, where the marker length varies per item.
- A nested list continues its parent item: the separation after the item's own closed
  paragraph ends the item's line instead of emitting the blank line (console:
  `_awaitingNestedList` / `deferToNestedList`); sibling lists keep the uniform blank-line
  separation.
- Prose wraps word-by-word, and an over-wide prose word breaks mid-word at the wrap boundary
  (`overflow-wrap: anywhere` semantics): a word that does not fit even on an empty line is
  split by binary search over measured prefix widths (never between surrogate halves), every
  fragment riding the wrap facts (`IsWrapContinuation`, `Href` on each). The console does not
  split either — `MarkdownStream.Write` hands an overflowing line to the terminal and relies on
  the terminal to reflow it, and a terminal's line wrap breaks mid-word at the width boundary —
  so the geometry backend completing its own wrapping to that granularity is the console model,
  not drift. The signal is the Write op's `preformatted` flag (the context's pre state — never
  the monospace family, which prose inline code and HTML tags share): pre-formatted content
  (fenced/indented code, the 17 code views, table cells) never breaks mid-word — except
  under `WrapCode`, where the style reinterprets the code frames' wide content as wrapped
  and the break completes it like prose (table cells keep the unsplit overflow — their
  content never rides the wrap path).
- Wide block-level pre content **pans instead of wrapping** (the pan group — a model
  decision completing the console's contract): the console relies on the terminal to reflow
  an overflowing line (`MarkdownStream.Write` hands the over-wide line to the terminal,
  whose wrap breaks mid-word at the width boundary; a segment wider than the whole line is
  not split) — a canvas has no reflow, so under a pan frame (`FrameSpec.IsPanGroup`) the
  sink stops wrapping entirely: one source line is one laid-out line at its intrinsic
  width, indentation preserved verbatim. Every born line stamps the pan-group facts — the
  group id (`LayoutLine.PanGroupId`, from a counter `Reset()` zeroes, so replay is
  deterministic and ids are stable across drain batches) and the line's intrinsic content
  width (`PanIntrinsicWidth`, stamped at line end). The table region stamps the same facts
  on its region line when the laid-out table exceeds the viewport — shrink-toward-floor
  stays the table's own rule, pan-at-floor is the last resort (the console's Spectre sizes
  columns to the console width, so the console never overflows). Which block declares a
  pan group is the recipe's knowledge — the core vocabulary stays generic (*pan group*,
  *viewport*). `MarkdownStyle.WrapCode` (the `WrapCode` bindable on both view families,
  default false) flips the handling of the code frames' wide content: the frames stay
  declared — band, inset and strip are chrome either way — but the sink wraps the content
  at prose granularity (word wrap + mid-word break at the boundary), stamps no pan group
  (no clip, no translation, no gesture claim; the copy collector's wrap-continuation join
  keeps the copied source intact) and the pan mechanism stays inert. The mode is
  interpreted at layout time — the stamped ops are parse-invariant — so a toggle is a
  replay, not a re-parse; tables are unaffected (the region line's floor-overflow pan is
  its own fact).
- The pan mechanism is **inert when nothing overflows** — a document without wide blocks
  lays out identically: the view holds one offset per group, clamped to
  `[0, widest stamped width − viewport]` after every drain-batch flush and every
  `Rebuild()` (deterministic ids → offsets survive resize and font change; mid-stream
  growth keeps the offset — the viewport position is relative to the group's left edge,
  which never moves). The renderer clips the group's lines to the group's viewport and
  translates by minus the offset; bands, the fenced header strip and bars are chrome and
  stay viewport-fixed. A horizontal drag starting inside an overflowing group pans it (the
  dominant axis of the first significant move wins; vertical drags scroll the parent
  `ScrollView`, taps keep their click semantics); hit-testing subtracts the group's offset.
- The horizontal rule's bar is centered in the **gap between the surrounding content**:
  the renderer finds the nearest non-blank line above (its box bottom) and below (its box
  top) and centers the bar between them. No offset inside the rule line's own box centers it
  everywhere: with a blank line above (after a paragraph) the balanced spot is the rule line's
  box top; after a heading (whose sub-document context drops its paragraph separation, so the
  rule line follows directly, its 6 pt bottom margin inside the heading box) the bar centers in
  the gap below the heading's margin — comfortable breathing room either way.
- The op stream is forward-only: lines are never mutated. One sanctioned exception: the
  **open** region line (the region family's exclusive slot) is refreshed — stamped facts
  and `Height`, never content mutation — until its `Close` seals it; that repaint **is**
  the region family's reason to exist. A resize or the first canvas-backed measurement is
  a **new layout pass** that replays the full op stream into a clean sink at the new width
  (`ops` + `Rebuild()`) — table events are ordinary ops, so the replay re-lays the table
  exactly.
- The `Stream` setter must clear the queue **and** the op list — forgetting the op list
  makes an in-app restart render the old document under the new one.
- Mixed-font runs share one baseline: the bounding-box `DrawString` overload pins each
  run's layout-box top to y and DirectWrite places the baseline at the font's ascent,
  so a monospace family renders higher (14 px: Consolas 12.88 vs Segoe UI 15.11).
  `MarkdownRenderer.Paint` shifts monospace runs down by `bodyBaseline - monoBaseline`
  (`Internal/DWriteTextMetrics`, DWrite COM interop; 0 when unavailable → top-aligned).
  A residual ~1 px ink-top difference between the families is cap-height design, not
  misalignment. Both metrics are per line: the heading frame's text scale (`FrameSpec.LineScale`,
  painted size = TextSize × scale) changes the font size the baselines are computed at.
- On Android every text run draws through the native path (`Internal/AndroidText.cs`, the
  `#if ANDROID` branch of `MarkdownRenderer.DrawTextSegment`): one cached
  `Android.Graphics.Paint` per font spec — named families resolve once through the same
  `IFont.ToTypeface` the canvas uses, the system monospace family keeps
  `Typeface.Create(Typeface.Monospace, …)` — and one `DrawText` per segment, the line-box top
  pinned to y via `− fontMetrics.Top` (the placement the canvas path's Top alignment produces,
  so mixed-font lines stay aligned). Baseline-seated decoration reuses the same cached metrics:
  `AndroidText.GetBaseline` exposes the baseline distance in DIPs (− `fontMetrics.Top`, divided
  by the canvas scale — the cached paint is sized in the canvas's native space, so the raw − Top
  is density-times too large); the renderer seats the link underlines just below it and the
  strikethrough at mid-x-height on it — size heuristics (0.9 × em, 0.4 × em) sit away from the
  native baseline and cut through the glyph bands. The canvas path is untenable for repaints: the
  bounding-box `DrawString` builds a `StaticLayout` per segment, and every `canvas.Font =`
  with a new font object re-resolves the typeface per segment (an asset-font load, or a full
  assets-folder enumeration), while every pan move invalidates the whole full-height view —
  a repaint is the whole document. Measurement keeps its split (`CoreViewBase.MeasureWidth`):
  system monospace measures natively — MAUI Graphics treats the system family name as a missing
  app font asset, so the canvas path cannot render it — everything else measures through the
  canvas. A registered `MonospaceFont` draws natively on Android too, through the registrar's
  own typeface resolution.
- Monospace runs keep the font's own advances: a space is exactly one character cell —
  measured at 14 px, Consolas advances 7.70 px for both 'H' and ' ' (ratio 1.000),
  while a Segoe UI space is 3.83 px (0.386 of its character). One monospace space is
  therefore ≈ 2× a proportional space, so inline code reads looser and its spaces can
  look "doubled" next to body text — the monospace contract (terminal semantics); not
  spacing drift, do not compress it.

### Token coverage

Every `MarkdownTokenType` (NTokenizers, `Languages/Markdown/MarkdownTokenType.cs`)
in enum order, each with its handling in `SharedCoreContext.WriteTokenAsync` (dispatched,
or intentionally left in the `default` case):

- [x] `Text` — inline content; whitespace-only outside a paragraph is block separation
- [x] `Bold`
- [x] `Italic`
- [x] `BoldItalic`
- [x] `Heading` (+`HeadingMetadata`)
- [x] `HorizontalRule`
- [x] `TypographicReplacement`
- [x] `Blockquote` — sub-document via `BlockquoteMetadata.ParseInlinesAsync` (nesting)
- [x] `UnorderedListItem` — item sub-document with a marker-gutter frame (list recipe)
- [x] `OrderedListItem` — item sub-document with a marker-gutter frame (list recipe)
- [x] `ListStart` — carries no geometry; intentionally left in the default case (the item
  recipe's continuation state owns its console behavior)
- [x] `ListEnd` — sets the receiving context's pending block separation (list recipe)
- [x] `CodeInline` — inline code: the raw code text (no backticks) inside a paragraph;
  plain-text style + the monospace family (`MonospaceFont`)
- [x] `CodeBlock` — fenced code: header strip with a copy button and the fence's
  language as its label, four-role highlighting from `CodeStyles.<Lang>`;
  unknown/empty language falls back to the plain preformatted path (see "Fenced code
  rendering" below)
- [x] `Table` — the region-family block: a live table region that grows as tokens
  stream in (see "Table rendering" below)
- [x] `TableRow` — a row event inside the table region (row 0 is the header)
- [x] `TableCell` — cell content streams through a frameless child context into the
  region's current cell; ragged rows pad/grow, nothing is dropped
- [x] `TableAlignments` — per-column alignment stamped on the wrapped cell lines
- [x] `Link` — label (or the URL for an autolink) in `MarkdownStyle.LinkColor` + underline; the URL rides the segment (`TextSegment.Href`) for click hit-testing
- [x] `Image` — one `WriteImage` op with the facts (label fallback alt → title → URL, the URL, the `=WxH` size hints); the sink interprets them at layout time through the image store — icon+label fallback (default), placeholder or resolved bitmap (see "Image rendering" below)
- [x] `Emoji`
- [x] `Subscript` — smaller font (70%), positioned 2px below baseline using DWrite metrics
- [x] `Superscript` — smaller font (70%), positioned 6px above baseline using DWrite metrics
- [x] `InsertedText` — green color styling
- [x] `MarkedText` — bright yellow highlight band (#FFE600), 6px extended bottom
- [x] `Strikethrough` — grey strike line at mid-x-height using font ascent metrics
- [x] `FootnoteReference`
- [x] `FootnoteDefinition`
- [x] `CustomContainer`
- [x] `HtmlTag` — the verbatim tag span (angle brackets included, one token per tag) as a
  monospace run in the HtmlTag accent color (`MarkdownStyle` inline style)
- [x] `ParagraphBlockStart` — paragraph state (opens the paragraph)
- [x] `ParagraphBlockEnd` — paragraph state (closes it, sets the pending break)
- [x] `IndentedCodeBlock` — pre block: monospace runs, leading spaces preserved (indented-code recipe)

Quirks observed in the stream: a fenced code block arrives
as a `CodeBlock` container whose metadata streams **language token classes, not
`MarkdownToken`** — each of the 17 languages has its own metadata type and token enum
(`CSharpToken`: `Keyword`/`StringValue`/`Comment`/`Number`/`Identifier`/...), and an
unknown/empty language yields `GenericCodeBlockMetadata` whose sub-document is plain
`Text` tokens (the indented-code shape). The fence's closing line ending and any
following blank lines arrive as whitespace-only `Text` after the fence token (the
renderer ignores separator whitespace and sets the pending block separation itself);
the generic fence's content has no trailing newline token inside it. ```` ```js ```` / ```` ```javascript ```` fold onto
`TypeScriptCodeBlockMetadata` (the tokenizer maps `js`/`javascript` onto TypeScript).
HTML is the only language with **nested sub-parses**: `<style>`/`<script>` inside an
html fence arrive as `StyleElement`/`ScriptElement` container tokens (empty value)
whose metadata (`CssCodeBlockMetadata`, `TypeScriptCodeBlockMetadata`) the handler
**must** drive via `ParseInlinesAsync` — skipping it desyncs the shared reader and the
CSS/JS content gets re-tokenized as HTML. An inline
code span arrives as a `CodeInline` with the raw code text (no backticks) inside a
paragraph. `TypographicReplacement` is emitted for `(c)`/`(C)`→©, `(r)`/`(R)`→®,
`(tm)`/`(TM)`→™, `(p)`/`(P)`→§, `+-`→± — with the replacement character as the token
value; ellipses, exclamation/question runs, dashes and smart-quotes stay plain
`Text`. An emoji shortcode arrives as an `Emoji`
token whose value is the bare name without the `:` markers; `:name:` inside inline code
stays `CodeInline`. `EmojiMetadata.TryGetUnicode` resolves a partial popular-shortcode
registry (~240 names) to the emoji character — well-known names like `alien`/`ok_hand`
resolve, `avocado` does not — so the renderer keeps the `:name:` text fallback. A list inside a blockquote is one `Blockquote` token whose sub-document carries the
complete `ListStart … ListEnd` structure, items paragraph-wrapped like any list item, nested lists inside the item's sub-parse. (The console reference runs on an
older NTokenizers stream, where this construct splits per quoted line — a blank line and a border gap per item — an old-stream artifact this renderer does not
reproduce.)
A footnote reference arrives as a `FootnoteReference` token inline in the paragraph,
its value the identifier without the `[^ ]` markers (also in `FootnoteMetadata.Id`).
A footnote definition is a line-start `FootnoteDefinition` token with an empty value,
whose `FootnoteDefinitionMetadata` lazily streams the content as a full markdown
sub-document through `ParseInlinesAsync` (paragraphs, lists, inline markup, nested
constructs), ending at a blank line, the start of the next definition, or end of
stream. Consecutive definitions arrive without separator whitespace between them (the
definition recipe synthesizes the separation), and inside a blockquote the content
reader strips the quote markers from the content lines. An inline HTML span arrives as one `HtmlTag` token whose value is the tag verbatim,
angle brackets included (`<br />`, `</kbd>`, `<!-- comment -->`, `<?pi?>`); a URI/email
autolink inside `<…>` arrives as a `Link` token instead. An unclosed
span (no `>`) stays plain `Text`. A custom container
(`::: name` … `:::`) arrives as one `CustomContainer` token whose value and metadata name
(`CustomContainerMetadata.Name`) are the trimmed container name; its content is a full
markdown sub-document streamed through `ParseInlinesAsync` (paragraphs, lists, quotes and
nested containers), the tokenizer stops at the closing `:::` line (an unclosed container
runs to end of stream), and the container interrupts an open paragraph like a heading. An
indented code block (four or more spaces) arrives as one `IndentedCodeBlock` token whose
sub-document streams plain `Text` tokens with literal newlines kept (no inline parsing, no
`ParagraphBlockStart`): the first four columns are removed, deeper indentation is kept, and
the trailing blank lines are dropped. The block's last line ending is not part of its
content: it arrives as whitespace-only `Text` after the block (ignored by the renderer,
which sets the pending separation itself). An image
(one token shape for inline and block-level alike — a "block" image is just a paragraph
whose only inline content is the `Image`; the same inside quote/list sub-documents) carries
`LinkMetadata`: no alt leaves `Text` null, a whitespace-only alt makes it `''`, and the
title survives in `Title`; the token value is the raw `![…](…)` source and is never
displayed. A `=WxH` / `=Wx` / `=xH` suffix parses off the URL into `Width`/`Height`
(int?, the size hints the sink's sizing rule reads). An unresolved reference-style image (`![alt][id]`, `![alt][]`, the shortcut
`![alt]`) never becomes a token: the parser validates the inline-image shape with
lookahead before consuming, so the raw source passes through verbatim as plain `Text`
(the same treatment reference-style links get); an image
inside `**bold**` produces no token (the raw source rides the `Bold` value); inside
`CodeInline` it stays literal. Data URIs and local paths (`./rel.png`, `/abs/path`,
`file:///…`) arrive as opaque URL strings. A table arrives as one `Table` container token
(`TableMetadata`) and fires **only on lines starting with `|`** (pipe-less GFM tables are
never tokenized); its `TableRow`/`TableCell` rows stream through the metadata's
`ParseInlinesAsync` only — skipping it stalls the shared reader — and cells carry inline
tokens only, no blocks and no newlines. `TableAlignments` arrives after the header row (or
never — no alignment row means all columns left), and `TableMetadata.Alignments` is already
set by then. A table inside a blockquote is one `Table` token spanning all quoted rows,
with `TableAlignments` in the same position the top-level parse produces
(`TableMetadata.BlockquoteDepth` carries the nesting to the table sub-tokenizer); the
delimiter row produces no token of its own. The table's last row ending arrives as
separator whitespace `Text` after the table token (the row grid itself stays structure);
the renderer ignores it and the recipe sets the pending block separation itself.

**Custom container rendering** (model decisions beyond the console, which has no container
handling): the container is a frame-family block (recipe
`Blocks/CustomContainerBlock.cs`) with the quote's left-side geometry (indent + bar +
padding, so a container's content column matches a quote's) plus a **band** — the frame
mechanism's extension for a background: `FrameSpec.BandBackground`/`BandAccent`, stamped
by the sink as `LayoutLine.Bands` (left edge + colors, outermost first) and painted by the
renderer per contiguous run of lines as straight-edged rectangles — a light background
across the remaining width plus an accent bar at the band's left edge, square corners
(the user's explicit request; the reference pictures are rounded). The frame contributes no
bar level — the band paints its own accent, leaving `BarDepth` semantics untouched. The
palette is keyed by container name in `MarkdownStyle.CustomContainerPalettes`
(case-insensitive; the built-in set mirrors the NTokenizers ToHtml callout palette:
note/info, tip/hint, important, warning/caution, danger/error) with
`DefaultCustomContainerPalette` (neutral gray) for unknown names — an unknown container
still reads as a container. Known limitation: a blockquote nested inside a container still
paints its bar at the uniform depth-X position (the pre-existing `DrawFrameBars`
simplification, same as a quote inside a list item) — it lands on the container's accent
bar instead of the container's content edge.

**Footnote rendering** (model decisions beyond the console — the console has no
dedicated footnote handling, only Pink1 styles): a reference renders the bracketed id
`[id]` as a superscript run — the caret is stripped from the source notation (the
console's `MarkdownFootnoteWriter` keeps the `[^id]` text; both the caret-free notation
and the superscript paint are this renderer's — a reference is a marker, not body text).
A definition renders as a block (recipe
`Blocks/FootnoteDefinitionBlock.cs`): a short rule above it (the GitHub-style footnote
separator: width capped by `MarkdownStyle.FootnoteRuleWidth`, default 250 pt, clamped by
the sink to the available content area; thickness `MarkdownStyle.FootnoteRuleThickness`,
default 1.5 pt — thinner than the blockquote bar; the horizontal-rule op carries the cap,
0 = full width), then the `[id]:` marker (caret stripped, like the reference) on a
marker-gutter frame — the list-item frame shape — the marker painted in the definition's
color via `FrameSpec.MarkerColor`, and the content in `MarkdownStyle.FootnoteColor`
(console Pink1 → light-theme violet). The definition's content is a real markdown
sub-document — paragraphs, lists and inline markup parse normally — and the definition's
color cascades through the whole sub-document via the context's content color (the way a
container's color cascades in HTML); links keep the link color. The definition sets the
pending block separation itself, because consecutive definitions
arrive without separator whitespace between them (the content reader hands the next
definition line to the parent).

**Indented code rendering** (model decisions beyond the console): the block
renders as a pre block — monospace runs in the body color on a light gray band
(`MarkdownStyle.CodeBlockBackground`, GitHub's code tint #F6F8FA; the band's accent falls
back to the background, so the box has no edge bar) with the content inset 6 pt on
both sides (the wrap shrinks by the right inset — `FrameSpec.RightInset`; the band
itself still runs to the edges). No bar and no `code:` label (the console's label and code border are terminal artifacts; a
rendered view does not need to announce the region; the band is this renderer's addition —
the user's request, the console's code region has no background). The recipe
(`Blocks/IndentedCodeBlock.cs`) declares the banded frame — which also makes Commit finish
the block's final line (the code's last line may lack its trailing newline) — and sets the
pending block separation itself; the separation blank lines are emitted at the parent,
outside the frame, so the band covers exactly the code lines. The frame is a pan group:
the code does not wrap and an over-wide block pans horizontally — the band stays
viewport-width (chrome, not content). Pre semantics: the sink preserves the leading
spaces of monospace runs — the line-start strip applies to proportional text only,
because in code a leading space is content.

**Fenced code rendering** (model decisions beyond the console): a fence
renders as a header strip + banded pre block. The strip is a fixed 28 pt line above
the band in `MarkdownStyle.CodeBlockHeaderBackground` (a step darker than the
`#F6F8FA` band) with a vector copy icon right-aligned — every fenced block gets one,
known or unknown language. The recipe (`Blocks/CodeBlock.cs`, the console's
`WireFencedCode` shape) is a 17-arm pattern switch on the concrete metadata type,
each arm one line into the language view's internal statics (`WriteFencedAsync`);
the fallback arm streams `GenericCodeBlockMetadata` through a preformatted child
context — the indented-code path. The strip carries the fence's language as its
label — the **raw fence string** (```PY stays 'PY', ```js stays 'js'), read from
`ICodeBlockMetadata.Language`, so an unknown language carries its raw string too
and an empty fence carries none — drawn left-aligned at the code's inset and
vertically centered in the strip (the label belongs inside the strip). The first
code line carries a top inset (`FrameSpec.FirstLineTopPadding`, 6 pt — the code
band's inset): the strip paints after the bands and covers the band's top
extension, so without the inset the code would sit flush against the strip; the
sink grows the first line's height by it and stamps it as `LayoutLine.TopInset`,
and the renderer paints the line's content below the gap (the indented-code band
needs no inset — there the 6 pt band extension above the first line is visible). The
band's frame is a **pan group**: code lines do not wrap (one source line, one laid-out
line) and an over-wide block pans horizontally — the strip and the band stay
viewport-width chrome (the label left, the copy icon right at the viewport edge:
`HitTestCopyIcon` needs no offset math).
Highlighting is four roles — keyword `#0000FF`, string `#A31515`, comment `#008000`,
number `#098658` (`CodePalette.Default`, GitHub/VS-light taste; the console's ANSI
colors are the artifact this rejects) — identifiers/operators/punctuation stay neutral:
color carries meaning, grammar gets none. The strip travels as its own output kind —
the `WriteCodeHeader` op — stamped as `LayoutLine.CodeHeader` (background, height, icon
rect, label + label X); the view hit-tests clicks against the stamped icon rect and
copies the code text of the band
run below it (the collector joins the run's lines with newlines — a wrap continuation
joins without one, so the copy is the source verbatim in both pan and `WrapCode` modes;
`Clipboard.SetTextAsync`, failures silent — a click mid-stream copies what has rendered
so far).

**Code views & the style API**: 17 public standalone views
(`CSharpView` … `YamlView`, under `Views/Code/<Lang>/`) render one language's source
on the same core — no block frame, but the base pushes a bare pan frame (width 0, no
bar) around the parse, so the view's content is a pan group like any fenced block (no
wrapping; over-wide source lines pan instead of running off the edge — `WrapCode`
flips it to prose-granularity wrapping) — `CodeViewBase`
adds a bindable `Stream` (the source of truth: the parse consumes the stream token by
token, so a chunked pump renders live), the `Source` string convenience mapping onto it
(the whole string; re-setting cancels the parse and re-parses, the `MarkdownView.Text`
pattern) and a bindable `MonospaceFont` (empty = the platform monospace default; a font
change rebuilds the layout), plus an abstract parse hook (the stream and the view's
`Encoding` bindable); the base closes the final
line after the parse (and pops the frame).
Each language's rendering knowledge is internal statics **in the view file** (second
type in the file, the `LayoutModels.cs` pattern): the `ColorFor` mapping switch,
`WriteFencedAsync` (what the fenced recipe calls) and the standalone tokenizer parse.
Styles: `CodePalette` (record + `Default`) seeds 17 `*Style` classes (four settable
role colors each), collected in the `CodeStyles` static registry — the one source of
truth both the views and the fenced recipe render from, so `CodeStyles.CSharp.Keyword
= ...` restyles every C# surface. No per-view `Style` property in v1 (app-wide
override by design); appending to a rendered `Source` string stays out of scope —
streaming content goes through `Stream`.
HTML's helper is the exception that drives the nested `<style>`/`<script>` sub-parse
with the nested language's own mapping and registry style.

**Table rendering** (the **region-family** block — the console's `MarkdownTableWriter`
live region translated to a canvas): a table renders as a real table —
1px grid, bold header row on a tinted background, zebra striping, per-column alignment — and
**grows while it streams**: every drain batch re-lays the whole table out from its origin
(`TableLayoutEngine`, run by the sink's `Flush`) and the renderer repaints it. The region is
**one `LayoutLine`** stamped with `Table` (a `TableLayout` of rows/cells/wrapped segment
lines) and `Height` — viewport culling and the resize replay work unchanged, and the region
line is born like any line (composed prefix, `BarDepth`, `Bands`), so a table inside a
blockquote or container inherits its bar/band for free. Columns are **content-sized** (the
console semantics, Colin's decision — ToHtml's `width: 100%` is deliberately not ported):
natural width = the cell's measured words + `2 × TableCellPaddingX`; on overflow columns
shrink proportionally toward a floor (widest word + padding) and a word wider than its floor
overflows unsplit — the table's own rule (the sink's mid-word prose break is out of the cell's
scope); pan engages only when the table cannot fit even at its floors — the flush stamps
the pan facts on the region line (the laid-out width becomes the group's intrinsic width)
and the table pans like any wide code block. Cells wrap greedily per column; alignment
per column (Left/Center/Right from `TableAlignments`) is stamped as each wrapped line's X
offset (centered lines measured on glyph extent — the last word's trailing space and any
trailing space-only segments excluded; a cell keeps every source padding space as its own
segment, and measuring on the raw line width makes the line start at the alignment edge).
Ragged rows: column count = the max cells seen in any row; short rows pad empty, wider rows
grow the table (no data dropped — ToHtml renders extras too). Header = row 0 (the tokenizer
does not mark it), its runs stamped bold unless already bold; zebra = body rows at odd
zero-based index (ToHtml's `tr:nth-child(even)` within the tbody). Style: `MarkdownStyle`
`TableBorderColor` (#DFE2E5), `TableHeaderBackground`/`TableZebraBackground` (#F6F8FA),
`TableCellPaddingX` (13) / `TableCellPaddingY` (6); the 1px grid width is a renderer
constant and the grid is border-collapse — neighbours share one hairline. Links inside cells
are clickable and underlined like body links (`HitTestLink` walks the cell segments with the
renderer's coordinate math). The recipe (`Blocks/TableBlock.cs`) stamps one new op kind —
`TableEvent` (`Open`/`Row`/`Cell`/`Alignments`/`Close`) — around the sub-parse, and the
cell content rides the existing `Write`/`WriteIcon` ops that the sink routes into the
open region's current cell: zero
duplicated inline logic. Layout is re-measured once per drain batch (the flush), not per op.
Known limitations: a marker frame with a table as its item's first content stamps the marker
on the line after the region (exotic; documented, not solved), and a lone alignment line
renders as an empty, height-0 region.

**Link rendering** (model decisions beyond the console — the console's
`MarkdownLinkWriter` emits Spectre OSC 8 hyperlinks, a terminal capability a canvas does
not have): a `Link` token is self-contained — `LinkMetadata.Url` plus the display `Text`,
and the label is **not re-parsed** (inline markup inside it stays literal; an autolink's
Text is the URL). The run renders the label (the URL when the label is absent) in
`MarkdownStyle.LinkColor` (GitHub's link blue vs the console's terminal Blue) with an
underline, and carries the URL on the segment (`TextSegment.Href`, stamped on every
wrapped fragment): the renderer paints **one continuous underline per run of consecutive
link segments** — the fragments' stamped widths include the words' trailing spaces, so
the spaces inside a link stay underlined instead of breaking the line into per-word
dashes — stopping at the last fragment's glyphs. An icon segment breaks the run and is
never underlined. The view hit-tests pointer clicks
against the link segments (on a pan-group line the hit x moves back by the group's
offset — links inside pan-able content stay clickable) — a click (press/release within
a few DIPs; a drag is a scroll) raises the public `LinkClicked` event and opens the URI
via `Launcher.OpenAsync` (failures silent).
The `PointerGestureRecognizer` does not capture while idle, so the parent ScrollView
keeps scrolling until a pan starts — from that moment the view claims the gesture for
its remainder (`CoreViewBase.TryClaimPointer`, a per-platform projection): Android asks
the ancestor ViewGroups not to intercept (`RequestDisallowInterceptTouchEvent` up the
parent chain — the ScrollView intercepts on the first move whose vertical drift passes
the touch slop, with no dx comparison), so a vertical wobble cannot steal the pan
mid-drag; Windows captures the pointer, but the library carries no windows TFM, so that
branch never compiles today; iOS has no projection — the enclosing UIScrollView takes
the pan. Reference-style links (`[text][ref]`) are not resolved by the tokenizer
(plain `Text`).

**Image rendering** (fetch modes, sizing, alignment — model decisions beyond the console):
the `Image` token emits **facts**, never rendering — one `WriteImage` op (the label: alt →
title → URL fallback; the URL; the `=WxH` size hints) — and `SharedCoreSink` interprets
them **at layout time** through the view-held `ImageStore` (the `WrapCode` precedent: the
ops are parse-invariant). A bitmap that arrives late is a **full replay**
(`Rebuild()` + `Invalidate()`; `UpdateHeight` inside the Rebuild carries the grown height
and the chat auto-scroll) — no second sanctioned-refresh exception beside the table region.
The sink branches on the store:

- **Disabled (the default — neither fetch mode on)**: today's fallback pair, byte-identical
  — the drawn picture-icon marker (the renderer's own vector geometry,
  `InlineIconKind.Picture`; fixed palette constants in the renderer — brown frame #8B5E3C,
  blue sky #87CEEB, green mountains #4E8F3A, golden sun #FFC93C — decoration is not styled
  text; the icon sits 2 px below the line-box center) plus the clickable label in the link
  style. Goldens prove the default.
- **Enabled, cache miss**: one placeholder segment (`TextSegment.ImageUrl` set, `Image`
  null) carrying the icon + the label — the renderer draws it as the same icon+label unit,
  and the placeholder label keeps its underline via the draw path. The view's scan
  (after every drain batch and replay) fetches every unresolved URL.
- **Enabled, cache hit**: the resolved segment (`Image` + `ImageHeight` stamped): the sink
  computes the display size (points) and grows the line height; the renderer centers the
  bitmap vertically in the line box. Sizing (Offside viewer semantics): both `=WxH` sides —
  contain-fit into the box, aspect preserved; one side — that side fixed, the other follows
  the aspect; none — fit the available width, **never upscale**. The no-upscale compare
  needs like units: on Android the loader reports pixels, so the extents are
  density-normalised against `DeviceDisplay.MainDisplayInfo.Density` (what the Offside
  viewer did); the neutral TFM takes them as reported.

`DrawLinkUnderlines` skips image segments (a resolved bitmap is never underlined); the URL
rides `TextSegment.Href` so the click hit-test and `LinkClicked` → `Launcher.OpenAsync`
(failures silent — including the opaque data-URI/local-path URLs) are unchanged. The
`ImageStore` (`Internal/ImageStore.cs`, owned by `CoreViewBase`, handed to the sink
through an optional constructor parameter — the test harness is untouched): `Enabled`
(resolver or toggle), the URL-keyed `IImage` cache, `EnsureLoaded` (fetch only when
enabled, uncached, not in flight), the parse-generation guard (`ClearOps` bumps it —
stale arrivals after a `Stream` reset are dropped), and the default downloader: HTTP(S)
scheme guard only (`data:`/relative URLs stay the handler's job), `HttpClient` GET,
decode via the platform loader (`IImageLoadingService.FromStream` — `PlatformImageLoadingService`
direct under `#if ANDROID`, runtime-resolved on the neutral TFM; best-effort — an
unavailable loader silently stops fetching, the placeholder stands).

Public API (on `MarkdownView`): `ImageResolver` (`Func<string, Task<IImage?>>` — the
app's handler: package files, auth, custom schemes; **the handler wins over the toggle**;
a set re-interprets the recorded image ops like the toggle does — the setter replays, so a
late set starts the fetches the new mode enables)
and `DownloadImages` (bindable, default false — the HTTP fetch mode). Both are view/store
policy, not style; a failed resolver or download is silent everywhere (house taste —
Clipboard, Launcher). The cache is URL-keyed and cleared per parse (a new `Stream`
starts clean). Images in table cells are **never fetched** — cell content rides the
region slot, and an image inside an open region is always the fallback pair.

**Block image alignment**: at `EndLine`, a line whose only content is one **resolved**
image segment (+ whitespace-only segments) is a block image: `MarkdownStyle.ImageAlignment`
(the new public enum `MarkdownImageAlignment`: Left/Center/Right, default Left; the
`MarkdownView.ImageAlignment` bindable writes through to it and replays, the WrapCode
pattern) offsets the segment inside the frame's content box (`ContentX` to the available
right edge). Right is single-line right alignment — **no float semantics** (accepted
limitation: no text flows beside a block image). Inline images never align; they wrap
like the icon does. A placeholder does not align (the decision: resolved only). The
empty-URL guard (`![]()`) skips silently, mirroring the Link guard.

A document token dump is available from the probe project
`C:\Users\colin\.alta\scratchpad\ntokenizers-probe`
(`dotnet run -- <doc.md>` → `%TEMP\ntokenizers_stream_dump.txt`).

### Block recipes (block-recipe architecture)

Each heavy block family gets exactly one file under `Internal/SharedCore/Blocks/`. A
recipe owns three things:

1. **Sub-document dispatch** — the metadata check, the child `SharedCoreContext`
   (`context.CreateChild(frameSpec)`), the `ParseInlinesAsync` recursion, and the
   block's pending block separation (`context.RequestBlockSeparation()` — a layout
   policy: separator whitespace is ignored, so every recipe synthesizes its own
   separation).
2. **Frame declaration** — the `FrameSpec` (prefix width, bar level, optional marker
   text + marker color) computed from `MarkdownStyle`. The core carries the spec, never
   the block's geometry knowledge.
3. **Commit semantics** — for a frame-family block: finish the line, pop the frame,
   expressed generically through `Commit()` on the child context.

Recipes: `QuoteBlock` (bar frame), `ListBlock` (marker gutter — the fixed cell
and its gap are measured at the sink, because only the layout pass knows the font metrics;
no bar level), `HeadingBlock` (a frame that carries only a text scale — no prefix, no
bar: the console's bigger heading text, ratios in `MarkdownStyle`),
`CustomContainerBlock` (the quote's frame plus a band — background + accent colors from
`MarkdownStyle.CustomContainerPalettes`; no bar level), `IndentedCodeBlock` (a banded
pan-group frame — the gray code background + 6 pt inset, no bar — plus the preformatted
content state on the context), `CodeBlock` (the indented-code pan-group band plus the
header-strip op, the strip's label and the 17-arm metadata dispatch with the generic
fallback),
`TableBlock` (the region-family recipe — no frame: it stamps `TableEvent` lifecycle
ops around the sub-parse; the geometry lives in the sink's region slot and
`TableLayoutEngine`) and `FootnoteDefinitionBlock` (a marker-gutter frame for the
`[id]:` marker in the definition's color, plus the definition's content-color cascade
through the sub-document).
Model decision beyond
the console: every heading level renders bold, and the console's `FinalizeHeading`
separator line (`=`/`-`) and its level-1 `"** "` text decoration are deliberately not
ported — the size scale plus the bold weight carry the heading. Heading lines also declare
a small bottom margin (`FrameSpec.BottomMargin`, 6 pt): a scaled line box otherwise leaves
the glyphs almost touching the next line. The sink stamps the composed scale on
`LayoutLine.Scale` (the renderer must not derive it from `Height`, which carries the margin).
Scaled lines advance the cursor by the painted advance (measured body width × scale) — the
wrap test, the stamped width and the cursor must agree or words overlap.
A heading is the one block whose plain-`Text` style depends on state (heading vs body):
the context carries that heading state (set by the recipe, console: `InitializeHeading`)
and resolves it in its Text case — the console does the same via `StyleForContent`.
The list recipe also owns the console's nested-list continuation: the item wrapper
tracks the item's own closed paragraph, and a nested `ListStart` after it ends the item's
line (`ContinueLine()`) instead of emitting the blank line — the separation whitespace
in between never fires the pending break. `ListStart` is not dispatched — its console
behavior is that continuation state, which the item wrapper owns.

`SharedCoreContext` keeps a one-line delegation in its switch
(`case MarkdownTokenType.Blockquote: await QuoteBlock.WriteAsync(this, token);`).

**Two block families** (the console model):

- *Frame family* (quote, list item, footnote definition, code block) — owns a left-side
  `FrameSpec`; the context pushes it on open and pops it on commit.
- *Region family* (table) — owns an exclusive output region with an
  internal sub-layout and repaint. The sink carries at most **one open region** (the
  region slot): the region line is born like any line, the accumulated cell runs are
  re-laid by the layout engine once per drain batch (`Flush`), and the stamped result
  refreshes the line's `Height` + model until `Close` seals it — the forward-only
  invariant's one sanctioned exception (stamped facts, never content mutation). Pan is a
  stamp-level fact both families produce — the region line carries it too when the table
  overflows — but the slot itself stays table-specific: accumulation (the slot) and
  translation (pan) are different mechanisms. A future second region block reuses the
  slot; the table's own vocabulary stays in the recipe and the engine.

**Graduation rule** (the console's): small blocks (Text, Paragraph, HorizontalRule) stay
private cases in `SharedCoreContext`; there is no block registry or interface — abstract
only when a second block repeats the same shape.

**Vocabulary rule**: in the core files (`SharedCoreContext.cs`, `SharedCoreOp.cs`,
`SharedCoreOpQueue.cs`, `SharedCoreSink.cs`, `LayoutModels.cs`, `MarkdownRenderer.cs`,
`CoreViewBase.cs`, `Views/Markdown/MarkdownView.cs`) the words Quote/quote appear only as data — doc comments
referring to the console model and `MarkdownStyle` style keys — never as branching logic.
The core speaks generic vocabulary: frames, frame specs, stamped line facts
(`LayoutLine.BarDepth`, `LayoutLine.PanGroupId`), *pan groups*, *viewports* — which
block declares a pan group (fenced/indented code, the code views, the table at floor
overflow) is recipe knowledge. Block-specific meaning lives only in the recipe file and in
`MarkdownStyle`'s public properties (public API — do not rename).

**Golden-dump workflow** (verification for every block extraction — a green build is not
verification): before the refactor, dump the sink's line geometry to a file outside the
repo with a temporary probe in the view (per line: Y / bar depth / ContentX / first word
→ `%TEMP\ntokenizers_golden.txt`), and take a maui-devflow screenshot. After the
refactor, re-run and require a byte-identical dump plus a visually identical screenshot.

Adding a new block:

1. Dispatch its token in `SharedCoreContext.WriteTokenAsync` as a one-line delegation to
   its recipe under `Blocks/`; a container is a sub-document: recurse via its metadata's
   `ParseInlinesAsync` into a child context created with `CreateChild`.
2. If it has left-side decoration (bar, marker, gutter): the recipe declares a
   `FrameSpec` — no core change needed. Only a genuinely new output *kind* (e.g. the
   table's `TableEvent`) adds to `SharedCoreOp.cs`, `SharedCoreSink.cs` and
   `CoreViewBase.Apply`.
3. Match the console reference's behavior, then verify with the golden-dump workflow.

## Win2D gotchas (the MAUI `ICanvas` on Windows is Win2D, not Skia)

- Bare `DrawString(text, x, y, Left)` draws the text one `FontSize` higher than `y`;
  use the rect overload `DrawString(text, x, y, width, height, Left, Top)` to pin the
  line box top exactly at `y`.
- `ICanvas.GetStringSize` strips trailing spaces; derive the real space advance by
  difference (`"a a"` − `"aa"`) and add it back per trailing space (see
  `CoreViewBase.MeasureWidth`/`SpaceAdvance`).
- MAUI 11 `ICanvas` has `GetStringSize`, `Invalidate`, `StrokeSize`; it has no
  `MeasureString`, no `InvalidateVisual`, no `PathF.Closed`.

## Build and verify

- Build: `dotnet build src/Plugin.Maui.NTokenizers.ShowCase/Plugin.Maui.NTokenizers.ShowCase.csproj -c Debug -f net11.0-windows10.0.19041.0`
  (stop a running ShowCase first — it locks the build output). The ShowCase also
  multi-targets `net11.0-android` and `net11.0-ios` (buildable on this machine, but
  only the Windows TFM runs locally); the `Microsoft.Maui.DevFlow.Agent` package is
  Windows-TFM-only. iOS packaging/signing still requires macOS.
- Build the AiChat app the same way:
  `dotnet build src/Plugin.Maui.NTokenizers.AiChat.App/Plugin.Maui.NTokenizers.AiChat.App.csproj -c Debug -f net11.0-windows10.0.19041.0`
  (stop a running instance first — it locks the build output). Running it needs the local
  llama.cpp server reachable at the endpoint registered in its `MauiProgram.cs`.
- Both apps are GUI apps: launch them manually, never block on them.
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
- Field naming follows `.editorconfig` (root): private/internal instance fields are
  `_camelCase`, private/internal static fields are `s_camelCase`, const fields are
  `PascalCase`. Apply it to every field you write or rename — no exceptions.
- Layout geometry must match the console reference semantics; any difference must be a
  documented model decision, not drift.
