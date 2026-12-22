---
layout: default
title: "Styling"
---

# Styling

Two style surfaces: `MarkdownStyle` for the document (via [MarkdownView](/Plugin.Maui.NTokenizers/markdown)), and the `CodeStyles` registry for code coloring (see [Code Views](/Plugin.Maui.NTokenizers/code-views)). The theme is a fixed light theme — no dark mode.

## MarkdownStyle

One style instance per view; set it before the content renders (token colors are captured at write time):

```csharp
markdown.Style = new MarkdownStyle
{
    TextSize = 16,
    Foreground = Colors.Black,
    LinkColor = Color.FromRgb(0x09, 0x69, 0xDA),
};
```

For the body text color alone, the `Foreground` bindable on the view is the shortcut:

```xml
<md:MarkdownView Foreground="White" />
```

### Typography

| Property | Default | Purpose |
|----------|---------|---------|
| `TextSize` | 14 | Body font size in points. Line height = `TextSize` + `LineSpacing`. |
| `LineSpacing` | 4 | Space between all lines — the paragraph rhythm knob. |
| `Heading1Scale` | 1.6 | Text-size ratio of level-1 headings. |
| `Heading2To4Scale` | 1.35 | Text-size ratio of level 2–4 headings. |
| `Heading5AndAboveScale` | 1.1 | Text-size ratio of level 5+ headings. |
| `ScriptScale` | 0.7 | Size ratio of subscript/superscript runs. |
| `ScriptShiftRatio` | 0.35 | Baseline shift of sub/superscript runs, as a fraction of `TextSize`. |
| `FontFamily` | `""` | Base font family (the view's `Font` property overrides it). |

### Colors

| Property | Default | Purpose |
|----------|---------|---------|
| `Foreground` | Black | Default text color (body-family tokens resolve through it). |
| `ItalicColor` | DimGray | Italic text color. |
| `LinkColor` | GitHub blue | Link text color (underline is painted by the renderer). |
| `FootnoteColor` | MediumVioletRed | Footnote references and definitions. |
| `BlockquoteBar` | LightGray | Blockquote accent bar. |
| `HorizontalRuleColor` | LightGray | Horizontal rule. |
| `MarkHighlightColor` | #FFE600 | Highlight band behind `==mark==`. |

### Blocks

| Property | Default | Purpose |
|----------|---------|---------|
| `BlockquoteBarWidth` | 3 | Thickness of the blockquote accent bar. |
| `BlockquoteIndent` | 16 | Indent added per blockquote nesting level. |
| `BlockquotePadding` | 8 | Gap between the accent bar and the quote text. |
| `CodeBlockBackground` | #F6F8FA | Band behind code blocks (GitHub's code tint). |
| `CodeBlockHeaderBackground` | #EAEEF2 | Header strip above fenced code blocks. |
| `WrapCode` | false | Wrap wide pre content at prose granularity instead of panning. |
| `FootnoteRuleWidth` | 250 | Max width of the short rule above a footnote definition (0 = full width). |
| `FootnoteRuleThickness` | 1.5 | Thickness of that rule. |
| `TableBorderColor` | #DFE2E5 | The table grid's 1px border. |
| `TableHeaderBackground` | #F6F8FA | Header row background. |
| `TableZebraBackground` | #F6F8FA | Zebra body row background. |
| `TableCellPaddingX` | 13 | Horizontal cell padding. |
| `TableCellPaddingY` | 6 | Vertical cell padding. |
| `ImageAlignment` | Left | Block image alignment inside the frame's content box (the view's `ImageAlignment` bindable overrides). |

## Custom containers

Callout containers (`::: note` … `:::`) paint with a palette keyed by container name — `CustomContainerPalettes` (case-insensitive). The built-in set mirrors the NTokenizers ToHtml callout palette: note/info (blue), tip/hint (green), important (purple), warning/caution (yellow), danger/error (red). Unknown names render with `DefaultCustomContainerPalette` (neutral gray).

```csharp
markdown.Style.CustomContainerPalettes["warning"] =
    new CustomContainerPalette(accent: Colors.OrangeRed, background: Colors.MistyRose);
```

## WrapCode

By default wide block-level pre content (fenced/indented code, the code views) does not wrap: one source line is one laid-out line, and an over-wide block pans horizontally. `WrapCode = true` (or the `WrapCode` bindable) flips it: the content wraps at prose granularity — word wrap, and a word wider than the line breaks mid-word at the wrap boundary. The band, inset and header strip stay viewport-fixed chrome either way; tables are unaffected. Toggling it is a layout replay, not a re-parse.

## Fonts

`Font`/`MonospaceFont` on the view (or `MarkdownStyle.FontFamily`) take MAUI font family names — register them via `ConfigureFonts`. Unregistered names fall back silently; registration is lazy, at the first layout that needs the font.
