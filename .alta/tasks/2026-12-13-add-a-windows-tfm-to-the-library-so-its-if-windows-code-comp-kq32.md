---
title: "Add a windows TFM to the library so its #if WINDOWS code compiles"
kind: problem
status: pending
created: 2026-12-13
summary: "The library ships net11.0 + net11.0-android only, so #if WINDOWS is never defined: the WinUI pointer-capture branch in CoreViewBase.TryClaimPointer never compiles and the pan gesture is never claimed on Windows (mouse drags are unaffected — WinUI's ScrollViewer does not pan on drag; touch would lose the pan to the ScrollViewer)."
---

## Why

`src/Plugin.Maui.NTokenizers/Plugin.Maui.NTokenizers.csproj` targets `net11.0;net11.0-android`
only — no windows TFM — so the `WINDOWS` compilation symbol is never defined anywhere in the
library. The `#if WINDOWS` branch of `CoreViewBase.TryClaimPointer` (WinUI `CapturePointer`,
the pan gesture's claim) therefore never compiles: the evidence is that the net11.0 build is
green while the branch references `Microsoft.UI.Xaml.UIElement`/`Pointer` types the library
does not reference without a windows TFM. The gesture claim is inert on Windows: mouse drags
are unaffected (WinUI's ScrollViewer does not pan on a mouse drag), but on a Windows touch
device the ScrollViewer would take a pan as soon as its own slop trips — the claim never
happens — cancelling it mid-drag.

## What to do

Add `net11.0-windows10.0.19041.0` to the library's `TargetFrameworks` (standard MAUI library
TFM; `UseMaui` is already set), then verify: the library builds for all three TFMs
warning-free, ShowCase and AiChat build for `net11.0-windows10.0.19041.0` against the new
library TFM, and the capture branch compiles. Decide with Colin first: this changes the
library's shipping shape (a third TFM in the package) — whether the library carries platform
TFMs or stays net11.0+android is his call. On-device verification of the touch pan claim
needs a Windows touch device (Colin).

## Where

- `src/Plugin.Maui.NTokenizers/Plugin.Maui.NTokenizers.csproj` — `TargetFrameworks`.
- `src/Plugin.Maui.NTokenizers/Internal/CoreViewBase.cs` — the `#if WINDOWS` branch of
  `TryClaimPointer` / `ReleasePointerClaim`.
- `AGENTS.md` — the claim sentence already carries the caveat ("the library carries no
  windows TFM, so that branch never compiles today"); drop it once the TFM lands.
