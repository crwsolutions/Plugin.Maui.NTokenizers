# Plan: POC .NET MAUI Markdown control met NTokenizers (streamend)

## Doel

Functionele POC van een .NET MAUI control (`GraphicsView`-gebaseerd, geen Label/CollectionView,
geen extra afhankelijkheden) die Markdown **renderd terwijl tokens binnenstromen** via NTokenizers 9.0.0,
zoals dat in een AI-chatinterface gebeurt. De POC is al ingericht als class library voor het
uiteindelijke nuget-pakket (public API + XML docs + pack settings).

## Scope

**Wél (POC-eisen uit de opdracht):**
- Tokens tekenen terwijl ze binnenkomen (streaming)
- Her-layouten/herdrawen op resize
- Virtualisatie: alleen zichtbare regels renderen
- Scrollen: terug door de geschiedenis (drag), sticky-bottom autoscroll, jump-to-bottom
- Line-breaking (wrap) logic
- API: `Stream` + `Text` (convenience: MemoryStream → Stream); render-trigger op set Stream, set Text en Resize
- Testdata: `example_text.md` (paragrafen, `*example*`, blockquote + geneste blockquote)
- ShowCase-app waarmee het resultaat zelf (en via DevFlow) gecontroleerd kan worden

**Niet in scope (POC):**
- Token types die in `example_text.md` niet voorkomen (bold, headings, lists, tables, code, links, ...)
- Scroll-momentum (inertia) en muiswiel (follow-up)
- Dark-mode theming (vaste kleuren), nuget-publicatie, geautomatiseerde tests

## Projectstructuur

```
Plugin.Maui.NTokenizers/
├─ Plugin.Maui.NTokenizers.slnx
├─ example_text.md                 (bestaand)
└─ src/
   ├─ Plugin.Maui.NTokenizers/     class library, net11.0, UseMaui
   │  ├─ MarkdownGraphicsView.cs   public control (Stream, Text, Style, ScrollOffset)
   │  ├─ MarkdownStyle.cs          typografie, kleuren, indenties
   │  └─ Internal/
   │     ├─ TokenPipeline.cs       parse-loop + token-inname (thread-safe, coalesced notify)
   │     ├─ LayoutEngine.cs        tokens → regels + glyph runs (wrap, inkrementeel)
   │     ├─ LayoutModels.cs        LayoutLine / LayoutRun / blockdecoratie
   │     └─ MarkdownRenderer.cs    PaintSurface: virtualisatie + scroll + sticky bottom
   └─ Plugin.Maui.NTokenizers.ShowCase/   app, net11.0-windows10.0.19041.0
      ├─ MauiProgram.cs            #if DEBUG: AddDebug() + AddMauiDevFlowAgent()
      ├─ App.xaml / MainPage.xaml  MarkdownGraphicsView vult + Restart-knop
      ├─ ChunkedStream.cs          appendable, blok-wachtend Stream (simuleert AI-stream)
      └─ StreamingSimulator.cs     chunkt example_text.md (embedded resource) in tijd
```

**TFM's:** library `net11.0` (platform-onafhankelijk); ShowCase `net11.0-windows10.0.19041.0`
(.NET 11 / MAUI 11; SDK 11.0.100 en de maui-windows workload staan geïnstalleerd).
NTokenizers 9.0.0 is `netstandard2.0` → past overal.

## Public API (library)

```csharp
public class MarkdownGraphicsView : GraphicsView
{
    public Stream? Stream { get; set; }      // setter: annuleert eerdere parse, start nieuwe
    public string? Text { get; set; }        // convenience: UTF8 MemoryStream → Stream
    public MarkdownStyle Style { get; set; }
    public double ScrollOffset { get; set; } // geclamp naar [0, contentHeight - ViewHeight]
    public void ScrollToBottom();            // re-engage sticky bottom
}
```

- `Stream`-setter: `CancellationTokenSource` van eerdere parse annuleren, document wissen,
  nieuwe parse op `Task.Run`.
- `SizeChanged` → volledige re-layout + `InvalidateVisual()`.
- Viewport: de control ownst zijn `scrollOffset` zelf (geen ScrollView: de canvas zou dan meegroeien
  met de content tot een enorme native texture; met een eigen offset blijft de draw beperkt tot het
  viewport — virtualisatie inhakt pas echt).

## Architectuur

```mermaid
flowchart LR
    A[Stream] --> B[ParseLoop Task.Run]
    B --> C[MarkdownTokenizer.ParseAsync<br/>async per token, v9-contract]
    C -->|MarkdownToken| D[DocumentModel<br/>lock + coalesced notify]
    D -->|MainThread| E[LayoutEngine<br/>inkrementele wrap]
    E --> F[LayoutModel<br/>regels + glyph runs]
    F --> G[PaintSurface<br/>alleen regels in het viewport<br/>scroll-offset + sticky bottom]
```

### Parse-pipeline (Internal/TokenPipeline)

- `MarkdownTokenizer.Create().ParseAsync(stream, Encoding.UTF8, ct, onToken)` — v9 emittet async per
  token; het await in `EmitAsync` is de producer/consumer-grens (de tokenizer throttlet zichzelf naar de client).
- Container-tokens (`Blockquote`, `Heading`, `CodeBlock`, `IndentedCodeBlock`): `token.Metadata` is
  `InlineMetadata<MarkdownToken>` → `await metadata.ParseInlinesAsync(zelfdeHandler)`. Nesting
  (geneste blockquotes) valt hierdoor organisch uit: de handler rijdt recursief mee.
- **Nestingsdiepte** voor indent: zelf bijhouden (stack push op Blockquote-token, pop na
  `ParseInlinesAsync`). `BlockquoteMetadata.Depth` is primair-constructor-parameter en dus niet
  publiek bereikbaar — onze stack is het equivalent.
- `onToken` draait op de parse-thread: token in het documentmodel (lock), daarna coalesced
  `MainThread.BeginInvokeOnMainThread` (max. 1 notify per batch) → `InvalidateVisual()`.

### Layout & line-breaking (Internal/LayoutEngine)

- Draait op de main thread. Model: lijst van `LayoutLine { Y, Height, Runs }`,
  `LayoutRun { GlyphRun, X, Width, Style }` + per-regel blockdecoratie (blockquote-niveau).
- **Tekst → glyph runs:** per woord een `TextSource` (font/size/kleur per stijl) →
  `TextRenderer.Default.GetTextLines(...).First()` → breedte + `GetGlyphRunTransformations()`
  voor de daadwerkelijke `GlyphRun`'s.
- **Greedy word-based wrapping:** woord past niet op de huidige regel (cursorX + runWidth > maxWidth)
  → nieuwe regel. Woord breder dan de beschikbare breedte → per-tekens splitsen.
  Bij greedy wrapping is de positie van een geplaatst woord definitief (zolang de breedte constant
  blijft) → layout is **puur append-only/inkrementeel**; alleen resize vereist volledige re-layout.
- Token-semantiek (uit de MarkdownTokenizer-bron):
  - `Text("\n")` binnen open paragraaf → soft line break (nieuwe regel, geen extra ruimte)
  - `ParagraphBlockStart` / `ParagraphBlockEnd` → paragraafmarges; de `Text("\n")`-separator ná PEnd
    is al in de marge verwerkt (geen extra lege regel)
  - `Italic` → stijlvariatie, zelfde layout-pad
  - `Blockquote` → +1 indent-niveau (bar + padding); geneste blockquote = niveau 2
  - Token types die in `example_text.md` niet voorkomen: niet afgehandeld (POC)

### Scroll & virtualisatie (Internal/MarkdownRenderer)

De control ownst zijn viewport: `scrollOffset` in content-coördinaten, geclamp naar
`[0, maxOffset]` met `maxOffset = max(0, contentHeight - ViewHeight)`.

- **Scroll-terug (drag):** `PanGestureRecognizer` (basis-MAUI, geen dependency).
  - `Started` → onthoud `startOffset = ScrollOffset`.
  - `Recognized` → `ScrollOffset = Clamp(startOffset - e.TotalY)` (vinger naar beneden =
    naar oudere content = offset omlaag).
  - `Completed`/`Cancelled` → positie bevestigen; elke verandering → `InvalidateVisual()`.
- **Sticky bottom:** `isAtBottom = ScrollOffset >= maxOffset - 8pt`.
  - Nieuwe content terwijl `isAtBottom` → offset blijft aan de onderkant (chat-gedrag).
  - Gebruiker scrollt weg → following stopt; terug naar de onderkant → following hervat.
- **Jump-to-bottom:** bij `!isAtBottom` rechts-onder een chevron-knop (~32×32pt rounded rect,
  semi-transparant, chevron-path) op het canvas zelf getekend (geen extra control, geen Label).
  `TapGestureRecognizer` met position: tap binnen het chevron-rect → `ScrollOffset = maxOffset`.
- **Virtualisatie:** `PaintSurface` tekent alleen regels waarvan `[y, y+height]`
  `[offset - ViewHeight, offset + 2×ViewHeight]` snijdt (1-screen overscan), via
  `canvas.DrawGlyphRun(run, x, y - offset)`; blockquote-bars per regel als filled rect;
  paragraafmarges impliciet via Y-afstand. Buiten het viewport: niet getekend.
- **Resize:** volledige re-layout, daarna offset clampen en `isAtBottom` handhaven.

### Stijling (MarkdownStyle, POC-scope)

Exact de tokens uit `example_text.md`, niks extra's:

| Construct | Stijl |
|---|---|
| Text | 14pt systeemfont, standaard foreground |
| Italic | italic font-attribuut |
| ParagraphBlockStart/End | 8pt paragraaftussenruimte |
| Blockquote (genest) | 16pt indent per niveau + 3pt bar (gedempt) |

De stijl-mapping is tabellair ingericht (`MarkdownTokenType` → stijl), zodat er later
voor het nuget-pakket makkelijk bij te zetten is. Vaste lichte kleuren in de POC; theming is follow-up.

## ShowCase

- `MauiProgram.cs` (zoals opgegeven):
  ```csharp
  #if DEBUG
      builder.Logging.AddDebug();
      builder.AddMauiDevFlowAgent();
  #endif
  ```
- `Microsoft.Maui.DevFlow.Agent` 0.1.0-preview.14.26555.2 — PackageReference met
  `Condition="'$(Configuration)'=='Debug'"` (stand op nuget.org geverifieerd).
- `ChunkedStream`: kleine thread-safe `Stream` (queue + `SemaphoreSlim`); `Read` blokkeert tot
  er data is of de stream completed (sync-reads op thread-pool thread — geen deadlock, main thread
  wordt nergens geblokkeerd).
- `StreamingSimulator`: leest `example_text.md` (embedded resource), schrijft 2–8 tekens per ~30ms
  in de `ChunkedStream` → tokens verschijnen waarneembaar geleidelijk.
- `MainPage`: `MarkdownGraphicsView` vult + kleine **Restart**-knop (stream opnieuw afspelen;
  ook handig om resize gedrag te demonstreren).

## Verificatie

1. `dotnet build` beide projecten.
2. ShowCase starten (Windows).
3. **DevFlow MCP** (`maui-devflow`, al geactiveerd in deze sessie):
   - `ui status` → agent verbonden
   - `ui screenshot` op meerdere momenten tijdens de stream → tokens verschijnen geleidelijk
   - `ui resize` (nauwere + bredere window) + screenshot → her-wrap zonder verlies van content
   - `ui set-property` `ScrollOffset` (bijv. 0 = bovenaan) + screenshot → geschiedenis zichtbaar en
     nieuwe tokens verschijnen níet (following gepauzeerd); terug naar onderaan → following hervat;
     chevron alleen zichtbaar wanneer niet onderaan
   - einde van de stream: "This is the end." zichtbaar (sticky bottom), geneste blockquote met
     dubbele indent, *dolor sit amet* italic
4. Expectaties per gedrag:
   - *draw as they come:* eerste paragraaf woord voor woord zichtbaar, `*example*` italic
   - *resize:* volledige her-wrap, blockquote-bars blijven bij de juiste regels
   - *scroll:* ScrollOffset=0 toont de eerste regels; voor- en terugscrollen; jump-to-bottom
     naar de onderkant; de stream voert de view alleen mee als de gebruiker onderaan zit
   - *virtualisatie:* content hoger dan window; alleen viewport-regels in de draw
   - *line breaking:* lange zinnen van de nested quote wrappen op de beschikbare breedte

## Aannames (bevestigd)

1. **TFM:** library `net11.0` / ShowCase `net11.0-windows10.0.19041.0` (.NET 11 / MAUI 11);
   solution in het nieuwe `.slnx`-formaat.
2. **Viewport:** scroll-terug in scope: `PanGestureRecognizer` (drag) + sticky bottom + jump-to-bottom;
   momentum en muiswiel = follow-up.
3. **Styling-scope:** exact de tokens uit `example_text.md` (Text, Italic, paragrafen, geneste blockquote).
4. **ShowCase:** Restart-knop is de enige toevoeging naast de control zelf.
5. **Kleuren:** POC op vaste lichte waarden (geen dark mode).

## Risken

| Risico | Mitigatie |
|---|---|
| Tekst-pad `TextRenderer → GlyphRun → DrawGlyphRun` op MAUI 11 | Eerste stap is een 10-regels spike met statische tekst; fallback: woorden als image renderen (niet verwacht nodig) |
| Muis-drag op Windows via `PanGestureRecognizer` | Vroeg valideren in de spike; fallback: platform-specific pointer handler (Windows) |
| DevFlow-agent is preview (0.1.0-preview.14.26555.2) | Exacte versie staat op nuget.org (geverifieerd); alleen Debug |
| `StreamReader` over blok-kende custom stream | Sync-reads op thread-pool (niet main thread); `BaseTokenizer` behandelt read-fouten als EOF — de ChunkedStream gooit niets, die blokkeert netjes |
| `BlockquoteMetadata.Depth` niet publiek | Nestingsdiepte zelf tracken via handler-stacking |

## Uitvoeringsvolgorde (in Default mode)

1. Solution (`dotnet new slnx`) + beide projecten + package references; **spike**: statische tekst via
   glyph runs op GraphicsCanvas én `PanGestureRecognizer`-drag op Windows in een minimaal MAUI-window.
2. `ChunkedStream` + `StreamingSimulator`.
3. `TokenPipeline` (parse-loop, nesting via `ParseInlinesAsync`, coalesced main-thread notify).
4. `LayoutEngine` (greedy wrap, incremental, stijl-mapping, paragraaf/blockquote semantiek).
5. `MarkdownRenderer` (virtualisatie, scroll: pan + sticky bottom + jump-to-bottom, blockquote-bars) + `SizeChanged`-re-layout.
6. ShowCase afwerken + DevFlow-agent; draaien en verifiëren via DevFlow MCP (screenshots, resize,
   ScrollOffset); itereren tot alle vijf de gedragingen kloppen (stream, resize, virtualisatie,
   line breaking, scroll).
7. Afwerken: XML docs op public API, pack settings in library-csproj (PackageId, IsPackable).
