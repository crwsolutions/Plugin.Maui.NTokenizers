---
title: "Seat the Android strikethrough on the native baseline metrics"
kind: problem
status: pending
created: 2026-12-13
summary: "The strike falls back to segY + 0.4 × em on Android (DWrite metrics return 0 off Windows), while the native text path puts the baseline at segY − FontMetrics.Top (≈ 1.04 × em), so the strike crosses the upper part of the glyphs instead of mid-x-height (≈ 0.79 × em). Pre-existing; the AndroidText rewrite lowered the glyphs ~1–2 px and slightly worsened it."
---

## Why

`MarkdownRenderer.DrawTextSegment` seats the strikethrough at mid-x-height:
`strikeY = ascent > 0 ? segY + ascent − fontSize × 0.25 : segY + fontSize × 0.4`
(the DWrite branch). Off Windows `DWriteTextMetrics.GetBaseline` returns 0, so Android
always takes the 0.4 × em fallback — but the native draw path (`AndroidText`) pins the
line-box top to segY via − `FontMetrics.Top`, putting the baseline at segY + |Top|
(≈ 1.04 × em for Roboto). True mid-x-height is then ≈ segY + 0.75–0.79 × em, so the
strike lands in the upper third of lowercase glyphs (crossing cap height) instead of
through the middle. Pre-existing (the fallback predates the rewrite; the rewrite lowered
the glyphs ~1–2 px, slightly worsening it). Derived arithmetically from standard Android
FontMetrics — not yet verified on a device (not yet reported by Colin).

## What to do

Derive the Android strike Y from the same cached metrics the link underline now uses
(`AndroidText.GetBaseline`, same call pattern as `DrawLinkUnderlines`):
`segY + baseline − fontSize × 0.25`, mirroring the Windows DWrite branch. Verify on
Android with a strikethrough sample (the strike crosses mid-x-height, clear of the cap
tops); the Windows path stays untouched (#if ANDROID only).

## Where

- `src/Plugin.Maui.NTokenizers/Internal/MarkdownRenderer.cs` — `DrawTextSegment`,
  the Strikethrough branch.
- `src/Plugin.Maui.NTokenizers/Internal/AndroidText.cs` — `GetBaseline` (added by the
  underline fix; the strike would be its second consumer).
