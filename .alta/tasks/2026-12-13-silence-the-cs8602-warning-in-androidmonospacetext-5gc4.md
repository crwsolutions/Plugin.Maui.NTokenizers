---
title: "Silence the CS8602 warning in AndroidMonospaceText"
kind: problem
status: pending
created: 2026-12-13
summary: "Every net11.0-android build emits warning CS8602 (possibly-null dereference of the paint in TryDraw, AndroidMonospaceText.cs:40) — a null-state-analysis artifact; GetPaint always returns a non-null paint. Pre-existing, unrelated to spoork A."
---

## Why
Every `net11.0-android` build of the library emits `warning CS8602: Dereference of a possibly null reference` at `src/Plugin.Maui.NTokenizers/Internal/AndroidMonospaceText.cs(40,64)` — the `paint` dereference in `TryDraw`. Pre-existing (the file is untouched since `fd4c8c6`), unrelated to spoork A; it surfaces when the library builds with all TFMs.

## What to do
`GetPaint` always returns a non-null paint (a cached dictionary entry or a freshly created one), so the warning is a null-state-analysis artifact of the `TryGetValue` out. Silence it at the source — e.g. `return paint!;` or a when-not-null-friendly local — and confirm the Android build is warning-free.

## Where
`src/Plugin.Maui.NTokenizers/Internal/AndroidMonospaceText.cs` (`GetPaint` / `TryDraw`).
