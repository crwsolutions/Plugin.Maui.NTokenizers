---
title: "Render colour emoji on Windows (Win2D monochrome path)"
kind: problem
status: pending
created: 2026-12-06
summary: "On Windows the emoji glyphs render as flat monochrome outlines filled with the emoji style colour, because MAUI's Win2D canvas backend never sets CanvasDrawTextOptions.EnableColorFont; Android verified good, iOS unverified."
---

## Why

Colin tested on Android (2026-12-06): colour emoji render correctly there (system fallback to Noto Color Emoji). On Windows the same `:alien:`/`:ok_hand:` shortcodes render as flat monochrome glyph outlines filled with the emoji style brush (DarkGoldenrod — "geel met beperkte vormgeving").

Root cause (verified in source):
- MAUI's Win2D backend (`src/Graphics/src/Graphics/Platforms/Windows/PlatformCanvas.cs`, compiled as `Microsoft.Maui.Graphics.Win2D.W2DCanvas`) creates its `CanvasTextLayout` with `Options = Clip` only — `EnableColorFont` appears nowhere in the dotnet/maui source.
- Win2D itself supports colour emoji when that flag is set: microsoft/Win2D#909 ("already supported, just set CanvasTextLayout/Format.Options to EnableColorFont"); microsoft/Win2D#937 (open) shows `DrawGlyphRun` ignoring the flag — our path uses the layout path, not glyph runs.
- The library targets plain `net11.0` (UseMaui), so it cannot compile-reference the Windows-only Win2D types; a fix needs either a reflection helper into `W2DCanvas.Session` (public but flagged for removal in the MAUI public API file) or a `net11.0-windows10.0.19041.0` TFM split for the library.

Colin decided on 2026-12-06 to leave it as is for now ("misschien maar laten zitten"), hence a task instead of a fix.

## What to do

- Spike: confirm at runtime which `ICanvas` implementation arrives on Windows (`W2DCanvas` expected) and whether `Session` is reachable.
- Choose the route: reflection helper confined to one internal class (graceful fallback when the types are absent), or a Windows TFM split for the control library.
- Draw emoji-containing runs with `EnableColorFont` so DirectWrite falls back to Segoe UI Emoji colour glyphs; keep the `:name:` text fallback path unchanged.
- Verify iOS too (expected to work via CoreText fallback to Apple Color Emoji — unverified).
- Decide whether literal emoji characters inside `Text` tokens (not shortcodes) should get the same treatment.

## Where

- `src/Plugin.Maui.NTokenizers/Internal/MarkdownRenderer.cs` (`DrawTextSegment` — the single `DrawString` call site).
- `src/Plugin.Maui.NTokenizers/MarkdownGraphicsView.cs` (`MarkdownDrawable.Draw` — where the platform `ICanvas` arrives).
- `src/Plugin.Maui.NTokenizers/Plugin.Maui.NTokenizers.csproj` (TFM question).
