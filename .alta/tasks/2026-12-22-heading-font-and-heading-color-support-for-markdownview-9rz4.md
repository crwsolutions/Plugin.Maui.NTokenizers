---
title: "Heading font (and heading color) support for MarkdownView"
kind: gap
status: pending
created: 2026-12-22
summary: "Offside's MarkdownViewer renders headings in LuckiestGuy + yellow while the control has one proportional family (headings: body family, scaled + bold, body color). Adding HeadingFont/HeadingColor (style + bindable, per-heading-line font resolution, goldens unchanged by default) is required before the control can replace Offside's viewer without losing its heading look."
---

## Why

Offside's `MarkdownViewer` (`E:\repos\crwsolutions\offside\src\Offside\ContentViews\MarkdownViewer.cs`, `CreateSegmentFont`) renders headings in a **different typeface** than body text — LuckiestGuy (a display font) vs Fredoka — and paints them in yellow `#ffd600`. The control has only one proportional family (`Font`): headings render in the body family, scaled + bold, in the body color. `MarkdownStyle` has no heading-font or heading-color property. Replacing Offside's viewer with `MarkdownView` would therefore lose the heading look — found during the 2026-12-21 replacement evaluation (read-only).

## What to do

- Add a heading font family (e.g. `HeadingFont` bindable on both view families + a `MarkdownStyle` property) and a heading color (`HeadingColor`).
- Resolve the family per heading line: the sink already stamps heading facts (`LayoutLine.Scale`); heading lines need the font flag stamped, the renderer resolves the family for those runs, and wrapping/measurement must use that family's metrics.
- Default stays the body family (goldens byte-identical); verify with the golden-dump workflow.

## Where

- `src/Plugin.Maui.NTokenizers/Views/Markdown/MarkdownStyle.cs` (properties), `Views/Markdown/MarkdownView.cs` (bindable write-through, WrapCode pattern), `Internal/SharedCore/SharedCoreSink.cs` (heading line facts), `Internal/MarkdownRenderer.cs` (family resolution per run), `Internal/CoreViewBase.cs` (font resolution/registration).
- Consumer context: the Offside replacement (`ExplanationPage`/`FifaRulesPage`); the TFM/MAUI-version blocker for that replacement is a separate concern (Offside is net10.0/MAUI 10, the control is net11.0/MAUI 11).
