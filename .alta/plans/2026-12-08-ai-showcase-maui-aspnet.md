---
title: AI chat showcase — MAUI frontend (Plugin.Maui.NTokenizers) + ASP.NET Core backend
status: in-progress
created: 2026-12-08
summary: Two new projects replicate the NTokenizers.ShowCase.ToHtml.AiChat demo — a streaming AI chat — but the MAUI frontend renders the token stream with the MarkdownView control instead of server-side HTML, porting the demo's specific autoscroll and input-box behaviour.
---

# AI Showcase: MAUI + ASP.NET Core

The existing demo (`NTokenizers.ShowCase.ToHtml.AiChat`) streams an LLM answer through a server-side Markdown→HTML converter and injects it into a browser page. This plan builds the same experience as two new projects in this repo: an ASP.NET Core backend that streams the **raw markdown** chunks of the LLM answer, and a MAUI app (`Maui.App`, from `dotnet new maui`) that feeds those chunks into `MarkdownView.Stream` so the library's own tokenizer + renderer do the drawing. When done, a chat turn in the MAUI app streams AI markdown — headings, lists, code, tables, links — rendered by the control, with the same welcome screen, centered-then-bottom input box, typing indicator and follow-the-stream autoscroll as the browser demo.

## What changes

### Backend — `src/AiChat.Api` (name open)

A minimal-API ASP.NET Core project, a direct port of `AiChatEndpoints.cs` minus everything HTML:

- **Kept**: Kestrel `MinRequestBodyDataRate`/`MinResponseDataRate = null`; `IChatClient` from the OpenAI SDK pointed at the local llama.cpp server (`http://localhost:8080/`, model `dummy`) — moved to `appsettings.json` (`Llm:Endpoint`, `Llm:Model`) with the same defaults; `POST /stream-chat` taking `{ messages: [{ role, content }] }` and streaming the answer.
- **Dropped**: the `Pipe` + `FlushStreamWriter` + `MarkdownConverter` chain. With no converter in between, the endpoint iterates `GetStreamingResponseAsync` and writes each chunk straight to the response with `WriteAsync` + `FlushAsync` per chunk — that flush is the whole streaming mechanism.
- **Dropped**: `/render-markdown` and the index page (the client renders locally), and the inert `<script id="assistant-markdown">` trailer — the client accumulates the raw markdown bytes it already reads and stores those as the assistant's history entry, so no trailer is needed.

```csharp
endpoints.MapPost("/stream-chat", async (HttpContext context, IChatClient chatClient) =>
{
    var request = await JsonSerializer.DeserializeAsync<ChatRequestDto>(context.Request.Body);
    context.Response.ContentType = "text/markdown; charset=utf-8";
    await foreach (var chunk in chatClient.GetStreamingResponseAsync(ToChatMessages(request.Messages), null))
    {
        if (!string.IsNullOrEmpty(chunk.Text))
        {
            await context.Response.WriteAsync(chunk.Text);
            await context.Response.FlushAsync();
        }
    }
});
```

Packages: `Microsoft.Extensions.AI` + `Microsoft.Extensions.AI.OpenAI` (same versions as the reference, 10.10.x). No CORS needed — the client is a native `HttpClient`.

The two Kestrel limit overrides are not decoration — per the article's "what breaks if you skip a piece" table, without them a bursty or quiet chat stream gets its connection aborted mid-answer (240 B/s rate window per write). And because the endpoint iterates the chat client inline (no separated `Task.Run` producer), the reference's `await aiStreamTask` error-surfacing concern does not exist here: a dead llama.cpp server propagates out of the endpoint and is logged by Kestrel, exactly like the reference's catch-and-rethrow.

### Frontend — `src/Maui.App` (from `dotnet new maui -n Maui.App`)

The template app, trimmed to one chat page, plus a `ProjectReference` to `Plugin.Maui.NTokenizers`. Both new projects are added to `Plugin.Maui.NTokenizers.slnx`. The repo convention (XAML + MVVM, fonts, DI registration) carries over; the chat page itself is XAML + code-behind plus a small `ChatService`, because the bubbles are dynamic views with live streams rather than bindable state.

**ChatPage layout** — mirrors `HtmlBuilder.cs`/`app.js` state-for-state:

```mermaid
sequenceDiagram
  participant U as User
  participant P as ChatPage
  participant A as AiChat.Api
  participant M as MarkdownView
  U->>P: type + Enter / Send
  P->>P: welcome off, input to bottom,<br/>user bubble (MarkdownView.Text = prompt)
  P->>P: assistant bubble + "…" typing indicator
  P->>A: POST /stream-chat {history}
  A-->>P: raw markdown chunks (flushed per chunk)
  P->>M: bytes → ChunkedStream (parse thread consumes)
  P->>P: ScrollToAsync(bottom) on every ContentHeightChanged
  A-->>P: EOF → accumulated text pushed to history
```

- **Header**: green (`#2E803E`) bar, "CRW | NTokenizers | AI Chat Showcase" — same title and colour as the browser demo.
- **Two states, one page**: initial state shows the welcome ("What are we going to do today?") centred and the input box centred (~45 % down, `.centered`/`initial-state`); after the first send it switches (IsVisible) to the chat state — `ScrollView` > `VerticalStackLayout` of bubbles, input pinned to the bottom row. The input bar itself (Editor + Send button, white, rounded, shadow) is the same control in both states.
- **Bubbles**: `Border` around each `MarkdownView` — user: green background, white text, right-aligned, max width 80 %; assistant: white background, shadow, left-aligned. The user prompt renders through `MarkdownView.Text` exactly like the browser demo renders it through `/render-markdown`.
- **Typing indicator**: an assistant bubble whose "…" label pulses (opacity `Animation`, 1 s loop), removed when the response headers arrive and the streaming bubble takes its place.
- **Input behaviour** (the ported specifics): input cleared on send; Send button disabled while streaming and re-enabled in `finally`; send is ignored mid-stream (`isStreaming` guard); Enter sends — on Windows via a platform handler on the Editor (Enter sends, Shift+Enter inserts a newline), on other platforms via the Send button.

**Streaming plumbing** (`ChatService` + `ChunkedStream`): `ChunkedStream` is copied from the ShowCase (it is demo code, not library API). `HttpClient.PostAsync(..., HttpCompletionOption.ResponseHeadersRead)`; a background task wraps the response stream in a `StreamReader` and pumps it into the `ChunkedStream` assigned to the assistant bubble's `MarkdownView.Stream`; the same loop appends the decoded text to a `StringBuilder` whose string becomes the history entry at EOF (raw markdown, never rendered output — the article's rule: the model must see its own words next turn, not markup). `CancellationTokenSource` per request, cancelled on `OnNavigatedFrom`. The backend base URL is one const (`ChatService.BaseUrl` — `http://localhost:5xxx`, with the `10.0.2.2` note for the Android emulator; only the Windows TFM runs locally).

Two stream details carried over from the article's failure list, both handled by this shape:

- **Multibyte UTF-8 split across TCP chunks** (the browser demo's `TextDecoder({stream: true})` equivalent): the pump decodes with `StreamReader` (it holds partial sequences until the rest arrives) and re-encodes to bytes for the `ChunkedStream`, and accumulates the *decoded* string — never raw bytes — so an emoji or `ë` split across two reads stays intact.
- **EOF must be signalled**: when the response ends (or is cancelled), `ChunkedStream.Complete()` is always called in a `finally` — without it `MarkdownView`'s parse thread waits on `Read` forever and the bubble never finalises (the article's `CompleteAsync()` row, on the client side this time).

**Autoscroll** — the browser demo's specific behaviour: `window.scrollTo(bottom)` on every chunk and every added message, unconditionally. The MAUI port subscribes to each streaming `MarkdownView.ContentHeightChanged` (the control's reported fact, per `StreamingPage.xaml.cs`) and calls `chatScroll.ScrollToAsync(0, stack.Height − scroll.Height, animated: false)`, plus one scroll per added bubble. Unlike the ShowCase's streaming pages there is deliberately **no pin-release** — the demo this ports always follows the stream; the pin variant stays an option if it turns out annoying in practice.

## Steps

- [x] 1. `dotnet new web` → `src/AiChat.Api`; port `Program.cs` (Kestrel limits, `IChatClient` DI from `appsettings.json`) and one `AiChatEndpoints.cs` (raw-markdown `/stream-chat`, flush per chunk) with the DTOs from `Messages.cs`; add the two `Microsoft.Extensions.AI*` packages.
- [x] 2. `dotnet new maui -n Maui.App` → `src/Maui.App`; add `ProjectReference` to `src/Plugin.Maui.NTokenizers`; add both projects to `Plugin.Maui.NTokenizers.slnx`.
- [x] 3. `ChatPage.xaml(.cs)`: header, initial/chat state toggle, bubble templates (user green right / assistant white left), typing-indicator bubble with pulse animation, input bar (Editor + Send button, disabled while streaming).
- [x] 4. `ChatService` + `ChunkedStream` copy: POST with `ResponseHeadersRead`, pump into `ChunkedStream` → `MarkdownView.Stream`, accumulate for history, per-request `CancellationTokenSource`, cancel on `OnNavigatedFrom`.
- [x] 5. Autoscroll wiring: `ContentHeightChanged` → `ScrollToAsync` bottom, unconditional; scroll on every added bubble; wire `ChatMessage` list → bubbles with correct MarkdownView source (Text vs Stream).
- [x] 6. Enter-to-send on Windows (Editor platform handler: Enter → send, Shift+Enter → newline); verify button-only send path elsewhere compiles.
- [ ] 7. Build both; run the live check below.

### Deviations / notes (found while implementing)

- `MarkdownStyle.Foreground`/`ItalicColor` were dead properties (the token-style dictionary hardcodes the colors), so the white user-bubble text was impossible. Fixed in the library: `GetStyle` resolves the body-family tokens (Text/Bold/BoldItalic/Italic) through the settable properties; defaults render identically.
- `CoreViewBase` enforces a 400 DIP minimum `HeightRequest` (Win2D surface floor), which would make every short chat bubble 400 px tall. Worked around demo-side: each bubble's `MarkdownView` lives in a host `Grid` whose `HeightRequest` tracks `ContentHeight` (see `ChatPage.HeightBuffer`). What removes it: a content-sized mode in the library.
- Bubble width: `MarkdownView` has no content-width measurement, so "max width 80 %" became a fixed 80 % of the chat width (user right, assistant left).
- `Response.FlushAsync()` no longer compiles in .NET 11 — the endpoint flushes `Response.Body` instead (same mechanism).
- WinUI 3's `KeyRoutedEventArgs.KeyStatus` carries no modifier info, so the Shift+Enter check reads the keyboard state via `GetAsyncKeyState`.
- The Windows `Editor` emits a **lone `\r`** as its line ending (documented MAUI quirk); `SharedCoreSink.Write` split on `'\n'` and stripped `'\r'`, so a multi-line user prompt lost its newlines and ran the words together. Fixed in the library: `Write` normalizes `\r\n`/`\r`/`\n` onto `'\n'` before splitting — default-identical for `\n`-only and `\r\n`-only documents (verified headless for all four forms, `sink-probe`).
- `MarkdownRenderer.Paint` filled the canvas with hard-coded white, which made the user bubble's white text invisible on the green bubble. Fixed (Colin's option A, 2026-12-08): the fill is now the host view's `Background` color (`(Background as SolidColorBrush)?.Color ?? Colors.White`), so `Background = Colors.Transparent` lets the bubble show through. No new public API; `CoreViewBase` still defaults `Background` to white, so all existing surfaces render identically.
- Both projects were renamed with the repo prefix on 2026-12-08 (Colin's request): `src/Plugin.Maui.NTokenizers.AiChat.Api` and `src/Plugin.Maui.NTokenizers.Maui.App` (namespaces, csproj names, ApplicationId and slnx updated with them).

## How it is verified

- [x] `dotnet build src/AiChat.Api` green; backend starts with `Start-Process` (never blocking) and `curl -N` on a `POST /stream-chat` against a running llama.cpp server shows chunked markdown arriving incrementally (verified 2026-12-08: timestamped chunk reads, 1-char chunks spread over the generation).
- [x] `dotnet build src/Maui.App/... -c Debug -f net11.0-windows10.0.19041.0` green (all three TFMs — android/ios/windows — build clean).
- [ ] App launched manually; verified with maui-devflow (`maui_tree` + `maui_screenshot`): initial state (welcome + centred input) matches the browser demo; after send, input at bottom, user bubble rendered as markdown, typing indicator, assistant answer streams in with headings/lists/code and the view follows the bottom; Enter sends; Send disabled mid-stream.
- [ ] Second turn carries history (ask "wat zei ik earlier?" — the answer references the first message, proving the accumulated markdown went back to the backend), and a prompt that makes the model emit emoji/unicode renders intact (multibyte chunks split across reads stay whole).

## Decisions

| Decision | Choice | Why |
| --- | --- | --- |
| Server-side rendering | Backend streams raw markdown; client parses | `MarkdownView.Stream` consumes the token stream itself; a converter on the server would be dead code |
| Assistant-history trailer | Client accumulates the raw bytes; no trailer | The `</script>`-escaping JSON trailer exists only because the browser can't see the source it renders |
| Flush mechanism | `Response.WriteAsync` + `FlushAsync` per chunk | No `TextWriter` in between, so the Pipe + `FlushStreamWriter` scaffolding has nothing to adapt |
| Autoscroll policy | Unconditional follow, as the demo | Explicit request to port that behaviour; the repo's pin-release stays an easy follow-up |
| Page pattern | XAML + code-behind + `ChatService` | Bubbles are live views with streams, not bindable state; VM indirection would fight the control |
| LLM config | `appsettings.json` with llama.cpp defaults | Reference hardcodes it; a showcase backend is more useful configurable, defaults keep it identical |

> **Open:** (a) Backend project name — plan assumes `src/AiChat.Api`; (b) is unconditional autoscroll (demo-faithful) really what you want, or the ShowCase's pin-release variant (scroll up = stop following)?

## Risks

- **Local LLM dependency**: the live check needs a llama.cpp server on `localhost:8080` like the reference uses; without it the endpoints return 500s and the app shows the error bubble (same as the demo).
- **Editor Enter handling** is a Windows platform-handler detail; if it fights the template's handler wiring the fallback is button-only send on all platforms — the demo's Enter-to-send is a desktop keyboard affordance.
- **Multiple streaming `MarkdownView`s in one ScrollView**: each grows its own `HeightRequest`; if the scroll math lags a frame during fast streams the scroll step re-checks on every `ContentHeightChanged`, so it converges — worst case a brief catch-up flicker.

## Out of scope

- Real image fetching, `/render-markdown` parity, HTML output anywhere, auth, persistence of chat history across app restarts, streaming cancellation UI (stop button), Android/iOS live runs (Windows TFM only, per repo norm).