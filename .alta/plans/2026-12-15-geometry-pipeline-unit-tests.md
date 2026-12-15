---
title: Headless xunit test project for the geometry pipeline (text -> ops -> LayoutLine facts)
status: done
created: 2026-12-15
summary: A net11.0 xunit project under tests/ that drives the real tokenizer, SharedCoreContext and SharedCoreSink with a deterministic fake measure, gating layout regressions on golden line-dumps; renderer/paint/UI stay manual (maui-devflow).
---

# Geometry-pipeline unit tests

The pipeline from markdown text to `LayoutLine` facts is pure logic once measurement is a
delegate — yet today its only regression gate is the manual golden-dump workflow (screenshot +
`%TEMP` probe). This plan adds `tests/Plugin.Maui.NTokenizers.Tests`: a headless xunit project
that replays the real `NTokenizers` stream through `SharedCoreContext`, the block recipes and
`SharedCoreSink` with a fake measure, and diffs per-line geometry dumps against golden files.
No canvas, fonts, device or dispatcher; no renderer/paint or UI tests — those remain manual
via maui-devflow screenshots, and this project explicitly does not replace them.

Verified seams this builds on:

- `SharedCoreSink` is `internal sealed` with ctor `(MarkdownStyle, MeasureWidthFunc)`,
  `MeasureWidthFunc(string, FontStyleType, int, bool)`, public-style `SetWidth/Reset/Write/...`
  methods and `Lines`/`ContentHeight` (`Internal/SharedCore/SharedCoreSink.cs`).
- The parse is drivable headlessly: `MarkdownView.StartParse` calls
  `MarkdownTokenizer.Create().ParseAndReturnSourceAsync(stream, encoding, token, root.WriteTokenAsync)`
  — a test `ISharedCoreWriter` replaces the queue with no other change.
- `MarkdownStyle` is public with settable properties (`WrapCode`, palettes, scales) — tests tune it directly.
- All `Internal/SharedCore` types are internal → one `InternalsVisibleTo` line.

## What changes

```mermaid
flowchart LR
  MD[Golden input .md] --> TOK[MarkdownTokenizer]
  TOK --> CTX[SharedCoreContext + block recipes]
  CTX --> REC[OpRecorder : ISharedCoreWriter]
  REC --> DISP[SharedCoreOps.Apply  shared with CoreViewBase]
  DISP --> SINK[SharedCoreSink + FakeMeasure]
  SINK --> LINES[LayoutLine facts]
  LINES --> DUMP[LineDumper] --> GOLD[expected .dump.txt]
```

The harness feeds the **real** tokenizer and the **real** context/recipes; only measurement is
faked and the queue is replaced by a recorder. Production dispatch is shared, not copied, so the
tests cannot drift from `CoreViewBase`.

### Project scaffolding

`tests/Plugin.Maui.NTokenizers.Tests/Plugin.Maui.NTokenizers.Tests.csproj` — `net11.0` only,
`ProjectReference` to the library (resolves its `net11.0` TFM). The setup mirrors the sibling
repo's proven test project (`C:\Users\colin\source\repos\crwsolutions\ntokenizers\tests\NTokenizers.Tests\NTokenizers.Tests.csproj`):

```xml
<PropertyGroup>
  <TargetFramework>net11.0</TargetFramework>
  <ImplicitUsings>enable</ImplicitUsings>
  <Nullable>enable</Nullable>
  <IsPackable>false</IsPackable>
  <OutputType>Exe</OutputType>
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="coverlet.collector" Version="10.1.1">…</PackageReference>
  <PackageReference Include="Microsoft.NET.Test.Sdk" Version="18.13.0" />
  <PackageReference Include="xunit.v3" Version="4.0.4" />
  <PackageReference Include="xunit.runner.visualstudio" Version="4.0.2">…</PackageReference>
</ItemGroup>
<ItemGroup>
  <Using Include="Xunit" />
</ItemGroup>
```

Add the project to `Plugin.Maui.NTokenizers.slnx` under a `/tests/` folder. The repo also gains
a `global.json` at its root, mirroring the sibling repo's, so `dotnet test` uses the
Microsoft.Testing.Platform runner the xunit.v3 stack expects:

```json
{
  "test": {
    "runner": "Microsoft.Testing.Platform"
  }
}
``` Golden files live in the project under
`Golden/inputs/*.md` + `Golden/expected/*.dump.txt`; the test locates the project by walking up
from `AppContext.BaseDirectory` to the `Plugin.Maui.NTokenizers.slnx` it finds (deterministic
locally; regen writes source files, the gate reads them).

Library csproj gains one item (the only production csproj change):

```xml
<ItemGroup>
  <InternalsVisibleTo Include="Plugin.Maui.NTokenizers.Tests" />
</ItemGroup>
```

### Two minimal seams (behavior-neutral extractions)

Tests must exercise real code, so two private members move out unchanged — a move, no behavior edit:

1. **Op dispatch** — `CoreViewBase.Apply` (the `SharedCoreWriteOp` → sink switch,
   `Internal/CoreViewBase.cs:369`) becomes `internal static void SharedCoreOps.Apply(SharedCoreSink sink, SharedCoreWriteOp op)`
   in a new `Internal/SharedCore/SharedCoreOps.cs`; `CoreViewBase` calls it. Without this the
   tests would duplicate the mapping and silently go stale when an op kind is added.
2. **Copy collector** — the string-building loop of `MarkdownView.CopyRenderedCode`
   (`Views/Markdown/MarkdownView.cs:235`) becomes `internal static string Collect(IReadOnlyList<LayoutLine> lines, int headerIndex)`
   in a new `Internal/CodeTextCollector.cs`; the view keeps the hit-test, the clipboard call and
   the empty-text guard. This is the seam test 8 needs to compare collected text with source.

`HitTestCopyIcon` and pan-offset clamping stay in the view (view-space coordinates, gesture
policy) — out of test scope, documented as manual.

### Harness (`Harness/` in the test project)

- `FakeMeasure : MeasureWidthFunc` — deterministic fixed char width: proportional 6, monospace 12
  (the ~2× monospace ratio mirrors the real space-advance contract; not realistic glyphs).
- `OpRecorder : ISharedCoreWriter` — appends every call to `List<SharedCoreWriteOp>` (1:1 with
  `SharedCoreOpQueue`'s mapping).
- `MarkdownPipeline` — one entry point:

```csharp
// markdown -> ops -> fresh sink -> lines, headless, UTF-8, viewport width 360.
IReadOnlyLayoutLine[] Lines = await MarkdownPipeline.RunAsync(
    markdown, style: new MarkdownStyle(), width: 360f, wrapCode: false);
IReadOnlyList<SharedCoreWriteOp> Ops = await MarkdownPipeline.RecordOpsAsync(markdown);
```

- `LineDumper` — one record per line, fixed columns: `idx | y | height | barDepth | contentX |
  panId | panWidth | wrapCont | topInset | scale | header | rule | bands | table | markers |
  firstWord`. Exact spelling fixed in step 4; it is the golden format's contract.

### Golden workflow (formalized)

- Every `Golden/inputs/*.md` has a matching `Golden/expected/*.dump.txt`; a theory test runs each
  input and diffs. On mismatch the test fails with a unified diff.
- Regeneration: set env var `NTOKENIZERS_REGOLDEN=1`, run the tests — expected files are rewritten
  from current output; the next run gates on them. A deliberate one-character expectation edit
  must fail the gate (proved in step 5).
- Goldens pin the geometry of NTokenizers 10.0.0: a package bump that changes the stream shows up
  as a golden diff to review — that is the gate working, not a failure to silence.

### Test batches (each maps to an AGENTS.md invariant)

- **A. Separation contract** — exactly one blank line between blocks; trailing newline adds none;
  whitespace-only `Text` never emits. Structural (blank-line counts from the dump) + golden
  `separation.md` (paragraphs, heading, rule, list, trailing `\n`).
- **B. Marker gutter & lists** — `- a` and `22) b` start content at the same `ContentX` (fixed
  cell); `100. c` shifts by design; nested list continues its parent item (no blank line between);
  sibling lists keep the blank line. Golden `lists.md` + structural X assertions.
- **C. Wrap & mid-word break** — an over-wide prose word breaks at the boundary (`IsWrapContinuation`);
  fragments never split a surrogate pair (assert no fragment ends low-surrogate / starts high-surrogate,
  e.g. astral-plane chars repeated); pre-formatted content does not break. Golden `wrap.md`.
- **D. Pan groups & WrapCode** — wide fence stamps `PanGroupId`/`PanIntrinsicWidth`; the same ops
  replayed with `WrapCode = true` stamp no pan facts and wrap at prose granularity; indented code
  pans; the mechanism is inert on a narrow document. Golden `wide-fence.md` (+ `.wrapcode.md`
  variant input reusing the same content via a style flag in the test table).
- **E. Replay determinism** — one recorded op stream replayed into two fresh sinks at the same
  width yields byte-identical dumps (ids stable); `Reset()` + replay reproduces the first dump.
- **F. Table streaming** — apply the op stream in chunks with `Flush()` between: the region line's
  `Height` grows per chunk; ragged rows pad to the max column count; `TableAlignments` stamp cell
  line X offsets; a table wider than the viewport at its floors stamps pan facts. Golden
  `table.md` (ragged + aligned) + chunked structural test.
- **G. Copy collector** — `CodeTextCollector.Collect` output equals the fence's source verbatim in
  both pan and `WrapCode` modes (wrap continuation joins without a newline); the stamped icon rect
  is inside the header line (hit-test facts, coordinates only).
- **H. Stream-quirk goldens** — at least one input per documented quirk: typographic replacements
  (`(c)`/`+-`), emoji resolved (`:alien:`) and unresolved (`:avocado:` fallback), inline code,
  strike/mark/sub/sup decorations, nested blockquote + list-in-quote, custom container (known +
  unknown name), footnote reference + consecutive definitions + in-quote, fenced csharp (4 roles)
  + html with nested `<style>`/`<script>` + unknown language + empty fence, indented code,
  link/autolink/image fallback + unresolved reference-style passthrough, heading scales 1–6,
  and the repo-root `example_text.md` as the big combined golden.

## Steps

- [x] 1. Scaffold `tests/Plugin.Maui.NTokenizers.Tests` mirroring the NTokenizers.Tests csproj (net11.0, xunit.v3 4.0.4 stack, ProjectReference), add the root `global.json` (MTP test runner) and the slnx entry, one trivial passing test. Verify: `dotnet test tests/Plugin.Maui.NTokenizers.Tests` green.
- [x] 2. Add the `InternalsVisibleTo` item to the library csproj. Verify: a test compiles that constructs `new SharedCoreSink(new MarkdownStyle(), (_, _, _, _) => 0)`.
- [x] 3. Extract the two seams: `SharedCoreOps.Apply` from `CoreViewBase.Apply`; `CodeTextCollector.Collect` from `MarkdownView.CopyRenderedCode`. Verify: library + ShowCase + AiChat build green (Windows TFM); the extractions are pure moves.
- [x] 4. Build the harness (`FakeMeasure`, `OpRecorder`, `MarkdownPipeline`, `LineDumper`). Verify: a harness test dumps a two-paragraph document and the dump is stable across runs.
- [x] 5. Golden tooling: `Golden/` folders, repo-root discovery, `NTOKENIZERS_REGOLDEN=1` regen, diff-on-mismatch theory test. Verify: regen writes files; a hand-broken expectation fails; restored, it passes.
- [x] 6. Batch A (separation) + Batch B (gutter/lists) goldens and structural tests. Verify: green; goldens reviewed once by hand against AGENTS.md invariants.
- [x] 7. Batch C (wrap/mid-word) + Batch D (pan/WrapCode). Verify: green; D asserts the same op list renders differently under the flag.
- [x] 8. Batch E (replay determinism) + Batch F (table streaming). Verify: green; F shows Height strictly growing across chunks.
- [x] 9. Batch G (copy collector) + Batch H (quirk goldens, incl. `example_text.md`). Verify: green; every quirk bullet in AGENTS.md "Quirks observed in the stream" has a named golden input (checklist in the test file's comments).
- [x] 10. Final gate: `dotnet test` on the test project plus builds of all three projects. Verify: all green; `git status` shows only test-project files, the csproj `InternalsVisibleTo` line, the two seam files and the slnx entry.

## How it is verified

- [x] `dotnet test tests/Plugin.Maui.NTokenizers.Tests` — all tests pass, no skips.
- [x] `dotnet build src/Plugin.Maui.NTokenizers/Plugin.Maui.NTokenizers.csproj` and both app csprojs (Windows TFM) — green, no new warnings.
- [x] `NTOKENIZERS_REGOLDEN=1 dotnet test ...` then plain `dotnet test ...` — regen is idempotent (second run passes without the env var).
- [ ] Manual spot-check unchanged: ShowCase still renders via maui-devflow screenshot (the seams are moves; a render diff would mean a seam drifted).

## Decisions

| Decision | Choice | Why |
| --- | --- | --- |
| Test setup | Mirror the sibling repo's NTokenizers.Tests (xunit.v3 4.0.4, runner 4.0.2, Test.Sdk 18.13.0, coverlet 10.1.1, `OutputType Exe`, `<Using Include="Xunit" />`) | Colin's request; the exact stack is proven on net11.0 in the sibling repo |
| Fake measure | proportional 6 / monospace 12 per char, style/weight ignored | Deterministic and consistent; ~2× ratio mirrors the real space contract; realism is out of scope |
| Viewport width | 360 DIP constant in the harness | Phone-like; wide enough for prose wraps, narrow enough that pan tests overflow |
| Op dispatch in tests | extract `SharedCoreOps.Apply`, share with `CoreViewBase` | A copied switch would test the copy and drift on new op kinds |
| Collector in tests | extract `CodeTextCollector.Collect` | Same drift argument; the clipboard/platform parts stay untested (manual) |
| Regression gate | golden dumps diff; structural assertions complement | Task constraint: goldens gate, structure explains |
| Golden location | inside the test project, source-path discovery from the test assembly | Regen must write the real files; walking to the slnx is deterministic locally |

## Risks

- NTokenizers 10.0.0 stream behavior is pinned by the goldens; a future package bump changes token
  streams and trips the gate — intended: the diff is the review artifact.
- Fake measure means goldens validate geometry *logic* (order, separation, stamping), not pixel
  fidelity against real fonts — stated scope, not a gap to fix here.

## Out of scope

- Renderer/paint tests (`MarkdownRenderer`, Win2D/DWrite specifics), UI/device tests, gesture and
  pan-offset clamping, hit-testing coordinates beyond stamped-fact checks — manual via maui-devflow.
- Any layout/behavior change to the library beyond the two move-only seams and the csproj line.
- Real font metrics, `CoreViewBase` plumbing (fonts, dispatcher, gestures), ShowCase/AiChat changes.