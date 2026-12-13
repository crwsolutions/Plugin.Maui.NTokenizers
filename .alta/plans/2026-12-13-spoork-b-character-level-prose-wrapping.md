---
title: Character-level breaking of over-wide prose words in the sink's wrap
status: done
created: 2026-12-13
summary: A prose word wider than the full wrap width (long URL, autolink, inline code, HTML tag span) breaks mid-word at the wrap boundary instead of overflowing the canvas edge; pre-formatted content (fenced/indented code, code views, tables) keeps its unsplit-overflow behavior for spoork A.
---

# Character-level wrapping of indivisible inline words in prose

Today the sink wraps greedily word-by-word and a word wider than the whole available
line overflows unsplit — on a narrow phone (the AiChat bubbles) a 90-character URL
runs off the canvas edge. After this change, prose reflows like a browser's
`overflow-wrap: anywhere`: a word that does not fit even on an empty line breaks
mid-word at the wrap boundary (no hyphenation), and every fragment rides the
existing wrap machinery (`IsWrapContinuation`, `Href` on every fragment). Pre-format
content — fenced code, indented code, the 17 standalone code views, tables — is
explicitly untouched; it gets horizontal scrolling in spoork A instead.

## What changes

### The break-at-width fallback lives in `WritePart`'s word loop

[SharedCoreSink.cs](src/Plugin.Maui.NTokenizers/Internal/SharedCore/SharedCoreSink.cs#L799)
already owns the wrap decision per word. The fallback composes *after* the existing
word-wrap test, never replacing it: the existing test still moves a word to a fresh
line when it overflows a **partially filled** line, and only when the word still does
not fit from the fresh line's content start does the character-level break fire.
Words that merely overflow a partially filled line are never split.

```mermaid
flowchart TD
  A[word measured, advance = w × lineScale] --> B{line has content and<br/>cursor + advance > wrapWidth?}
  B -- yes --> C[EndLine / StartLine<br/>IsWrapContinuation]
  B -- no --> D
  C --> D{prose (not preformatted) and<br/>advance > wrapWidth − cursorX?}
  D -- no --> E[stamp word as one segment, cursor += advance]
  D -- yes --> F[emit longest fitting prefix fragment,<br/>remainder → fresh line (IsWrapContinuation),<br/>repeat until the remainder fits]
```

The fallback loop (sketched shape, prose-only):

```csharp
// After the existing word-wrap check. Trailing space is split off first and
// rides the final fragment (it measures into the last fragment's width).
while (!preformatted && advance > wrapWidth - _cursorX)
{
    var cut = LongestFittingPrefix(core, wrapWidth - _cursorX); // ≥ 1 char
    AppendFragment(core[..cut]);                                 // X = _cursorX, stamped width = measured × scale
    core = core[cut..];
    EndLine(); StartLine(); _lines[^1].IsWrapContinuation = true;
    // re-measure the remainder; loop exits when it fits
}
```

Worked example (wrap width 100, prose, line 1 already carries `text `):

1. The 44-character word does not fit after `text ` → the **whole word moves to
   line 2** (the existing word-level wrap, unchanged — no split here).
2. The word alone still does not fit on empty line 2 → it breaks: fragment 1
   starts at line 2's content start ("original position") and fills it, the
   remainder continues on line 3, stamped as wrap continuations.

A word that merely overflows a partially filled line is never split — it moves
whole, and only an over-wide word on an otherwise empty line breaks.

`LongestFittingPrefix` binary-searches the substring widths via the existing
`_measure` callback (the measure callback already compensates space advances), so
each fragment's stamped width is exactly what the renderer paints. A split never
lands between the two halves of a surrogate pair (index backed off one UTF-16
unit). Subscript/superscript scaling and `CurrentLineScale` apply to fragments
exactly as to whole words — the wrap test stays in painted px against the
unscaled available area. Icon segments are untouched: `WriteIcon` keeps its own
indivisible-unit wrap test.

### The sink needs a `preformatted` signal it does not have today

The fallback must skip pre content, but today the sink cannot tell it apart:
indented code, generic fenced code, all 17 language views and the standalone code
views all write `monospace: true`, the same as prose `CodeInline` and `HtmlTag`
([SharedCoreContext.cs](src/Plugin.Maui.NTokenizers/Internal/SharedCore/SharedCoreContext.cs#L288)).
The honest signal is the context's existing `_preformatted` state
(`InitializePreformatted()`), threaded as one new internal flag:

- `ISharedCoreWriter.Write` gains `bool preformatted = false` (default — prose paths
  change nothing); `SharedCoreWriteOp` gains `Preformatted`; `CoreViewBase.Apply`
  forwards it; `SharedCoreSink.Write`/`WritePart` gate the fallback on it.
- `SharedCoreContext`'s Text case passes `preformatted: _preformatted` (the one
  place pre state exists). `CodeInline`/`HtmlTag`/heading writes stay prose.
- The 17 language views' write sites (`WriteFencedAsync` and the standalone parse
  pass, e.g. [CSharpView.cs](src/Plugin.Maui.NTokenizers/Views/Code/CSharp/CSharpView.cs#L47))
  pass `preformatted: true` — mechanical one-word edits.

Internal contract only (`SharedCoreOp.cs` + `SharedCoreSink.cs` + `CoreViewBase.Apply`
— the sanctioned place for contract changes per AGENTS.md); **no public API surface
changes**. Rejected alternative: inferring pre from the banded code frame — the
standalone code views run frameless, so geometry cannot carry the signal.

### Fragments keep every wrap fact (href, copy, underline)

Mid-word fragments are emitted by the same loop that already stamps
`Href = href` on every wrapped fragment, so click hit-testing
(`HitTestLink` walks every line's segments) and the renderer's one-continuous-
underline-per-run keep working with zero extra code: each fragment line paints its
own underline run, restarting at the line start — the browser behavior.

Mid-word breaks are stamped `IsWrapContinuation` on the fresh line, same as any
wrap. The only collector today is the fenced-code copy
(`CopyRenderedCode`, which joins continuations without a newline), and pre content
never breaks — but the stamp is the correct semantics anyway ("the line continues
the same source line"): if a general collector ever joins lines, a broken URL,
inline-code run or HTML tag copies back as its original unbroken source value.

### Docs record the model decision (AGENTS.md rule)

The console reference does **not** split either — `MarkdownStream.Write`
(`NTokenizers.Extensions.Spectre.Console/Writers/MarkdownStream.cs:196-203`):

> "A segment wider than the whole line simply overflows (it is not split)."

— but it hands the text to Spectre/`_console.Write` and **relies on the terminal to
reflow** the overflowing line, and a terminal's line wrap breaks mid-word at the
width boundary. The sink's own header already documents that difference
([SharedCoreSink.cs](src/Plugin.Maui.NTokenizers/Internal/SharedCore/SharedCoreSink.cs#L531):
"the console instead writes the part as is and relies on the terminal to reflow an
overflowing line — a canvas does not reflow, so the geometry backend must wrap on
its own"). This change therefore *completes* the backend's own wrapping to the
granularity the console delegates to the terminal — it is not drift away from the
console; the documented "overflow unsplit" rule becomes: prose breaks
mid-word (terminal-reflow parity), pre content overflows unsplit (spoork A adds
scrolling). The sink's header comment, the `Write` doc, `TableLayoutEngine`'s
"the sink's established rule" reference, and AGENTS.md's layout-invariants and
token-coverage notes get updated to say exactly this.

### Monospace specifics verified by inspection

A monospace space is exactly one character cell, and `_measure` already
compensates space advances, so per-character breaking is exact for `CodeInline`/
`HtmlTag` runs — binary search on substring widths is authoritative either way.
The DWrite baseline shift for mixed-font runs is computed **per line** and applied
to every monospace run on that line (`MarkdownRenderer.Paint`,
`bodyBaseline - monoBaseline`), so a wrapped monospace fragment on any line gets
the same shift as an unwrapped word — no fragment-specific handling. Android's
native monospace path (`AndroidMonospaceText`) feeds the same `_measure` and needs
no change.

## Steps

- [x] 1. Take the **before** golden dumps (temporary probe in the view, per AGENTS.md: per line Y / bar depth / ContentX / first word → `%TEMP\ntokenizers_golden_*.txt`) for three documents: (a) a baseline doc with no over-wide words, (b) the pre-content doc (fenced code in two languages, indented code, a table), (c) a screenshot of each via maui-devflow.
      — done at width 918 and 436 (saved under the scratchpad); overflow confirmed in the dump
      (2470px autolink / 2594px inline code / 2609px fenced string unsplit on the 918px line) and
      in Colin's screenshot (strings clipped at the window edge).
- [x] 2. Thread the internal `preformatted` flag: `ISharedCoreWriter.Write` + `SharedCoreWriteOp` + `CoreViewBase.Apply` + `SharedCoreSink.Write/WritePart` parameter; `SharedCoreContext` Text case passes `_preformatted`; the 17 language views' write sites pass `preformatted: true`. No behavior change — the build stays green and the golden dump from step 1(a) is still byte-identical.
      — done (17/17 view sites verified; both apps build green); the byte-identity check runs in step 5.
- [x] 3. Implement the character-break fallback in `WritePart` (longest-fitting-prefix binary search, surrogate guard, trailing space rides the final fragment, `IsWrapContinuation` on each fresh line) gated on `!preformatted`; update the sink header + `Write` doc comments, the `TableLayoutEngine` comment, and AGENTS.md (layout invariants + the model decision, citing the console reference).
      — done. Refinement over the sketch: the break condition tests the word's **core** (trailing
      space split off first) — an over-wide tail of invisible separator space never triggers a
      split; the space rides the final fragment as specified.
- [x] 4. Add the probe document (repo-external, streamed like the golden docs): a 90+ character URL as autolink and as `[label](url)`, a 90+ character inline-code span, a 90+ character verbatim HTML tag, an image with a long URL, plus a fenced code block and a table containing the same long strings (proof they do **not** break).
      — done: `%TEMP\ntokenizers_golden_docs\c-probe.md` (337–350 char strings, no spaces); the
      ShowCase Home/Streaming pages render it via the temporary `%TEMP\ntokenizers_golden\override.md` hook.
- [x] 5. Take the **after** golden dumps for docs (a) and (b) — both must be byte-identical to step 1 — and for the probe doc; verify the dump shows the break fragments at the wrap boundary with `IsWrapContinuation` and `Href` on every fragment; take a maui-devflow screenshot at a phone-narrow width (gross check only).
      — done at two widths. 918: (a) 25 lines and (b) 23 lines byte-identical to the BEFORE refs; probe doc 35 → 43 lines,
      exact fragment sums (autolink 2470.12 = 917.35+913.12+639.65; inline code 2593.98 = 915.97+915.97+762.03; HTML tag
      2647.86 = 915.97+915.97+815.91), `Href` + `IsWrapContinuation` on every fragment; fenced string (2609 px) and table
      (2560 px) unsplit. 438 (narrow re-run): the trailing-space case breaks into five fragments each ≤ the wrap width, the
      space rides the final fragment, the following text continues on that line, continuations stamped `IsWrapContinuation`;
      the separator space alone never triggers a split; code/table stay unsplit. Screenshot item: satisfied by the dump
      geometry (AGENTS.md: screenshots are gross checks, not line-geometry evidence); the live window is Colin's visual check.

## How it is verified

- [x] `dotnet build src/Plugin.Maui.NTokenizers.ShowCase/Plugin.Maui.NTokenizers.ShowCase.csproj -c Debug -f net11.0-windows10.0.19041.0` is green (ShowCase not running); build the AiChat app the same way.
      — both green with the change; re-confirmed green (0 warnings, 0 errors) after the probe and
      overrides were removed.
- [x] Golden dump of the no-over-wide-words document: **byte-identical** before/after — width 918 (25 lines); at the narrow
      widths (436 ref, 438 re-run) 26 lines, no over-wide words at either.
- [x] Golden dump of the pre-content document (fenced, indented, table): **byte-identical** before/after — width 918 (23
      lines); the out-of-scope paths are provably unchanged.
- [x] Probe-document dump: each over-wide prose word breaks at the wrap boundary (fragment stamped widths sum within `wrapWidth`), fragments carry `Href`, continuation lines stamped `IsWrapContinuation`; the same strings inside code/table remain unsplit — verified at 918 (exact sums) and 438 (incl. the trailing-space case).
- [x] maui-devflow screenshot of the probe doc at a narrow width: nothing crosses the canvas edge — substituted by the narrow
      dump (every prose fragment ≤ the wrap width; DevFlow screenshots do not reach the agent on this host); the live window
      is the gross visual check.

## Decisions

| Decision | Choice | Why |
| --- | --- | --- |
| Scope of the break | Every over-wide **prose** word, not only URL/code/tag runs | One generic rule (`overflow-wrap: anywhere` semantics); the three token families are just the common cases — a long plain word should not escape it |
| Pre-signal | New internal `preformatted` flag on the Write op | The context's existing pre state is the only honest signal; standalone code views are frameless, so geometry cannot carry it; no public API change |
| Copy semantics | Mid-word breaks stamped `IsWrapContinuation` | Copy joins continuations without a newline → the original unbroken source value is restored (URL, code run, tag) |
| Break granularity | Binary search on measured substring prefixes, ≥ 1 char, surrogate guard | Exact against the measure callback; terminates; never splits a UTF-16 pair |
| Trailing space | Rides the final fragment | Matches the existing "trailing space travels with the word" rule; an overflowing trailing space paints no glyph |
| Underline at a break | Each fragment line paints its own underline run | The renderer's per-line continuous-run rule already does this; browser behavior |
| Scope of the break (resolved) | Generic rule confirmed by Colin, 2026-12-13 | Answered in the first review: every over-wide prose word breaks |

## Risks

- Measure-before-canvas: the fallback uses the same `_measure` callback as the word path (canvas-backed once available, platform fallbacks otherwise), so fragment widths are exactly what paints — but the first layout pass on Android exercises the native monospace path; the probe doc covers it in the Windows golden dump, and the Android check stays a screenshot.
- The flag threading touches 17 language view files; a missed site would silently enable breaking in a fenced block. Mitigation: step 2's byte-identical dump on the pre-content doc catches any missed site before step 3 adds the break.

## Out of scope

- Horizontal scrolling for fenced/indented code, code views and tables (spoork A, planned separately) — their overflow behavior must not change here.
- Table cell breaking (`TableLayoutEngine` keeps its own unsplit rule).
- Hyphenation, break opportunities at punctuation, or CSS `word-break: break-all` semantics.
- Public API surface (`MarkdownStyle` gains no property; the flag is internal).