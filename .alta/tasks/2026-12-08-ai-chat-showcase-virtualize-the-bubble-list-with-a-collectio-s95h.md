---
title: "AI-chat showcase: virtualize the bubble list with a CollectionView"
kind: improvement
status: pending
created: 2026-12-08
summary: "The chat page hosts every bubble in a ScrollView > VerticalStackLayout; each finished MarkdownView keeps its Win2D surface, op list and layout lines alive, so a long history grows memory linearly. Switch to an ObservableCollection + CollectionView with KeepLastItemVisible once history scale matters."
---

## Why

`ChatPage` renders the conversation in a `ScrollView > VerticalStackLayout`, adding one `Border` per message. Every bubble's `MarkdownView` holds a Win2D surface, the full op list and all layout lines for the lifetime of the page — painting is already culled off-screen (`MarkdownRenderer` skips lines outside viewport + overscan), but the memory is not. For the showcase (a single demo conversation, faithful to the browser demo's plain scrolling divs) this is fine; for a real chat with hundreds of messages it grows linearly.

Colin raised this on 2026-12-08 after the stream finished: once a response is complete every `MarkdownView` is a static document, so recycling is safe by design — the ops-replay path (the same one a resize uses) rebuilds a re-attached view, and the only live view (the streaming bubble) is always the last item, in viewport, never recycled.

## What to do

1. Replace `ChatStack` (VerticalStackLayout) with a `CollectionView`:
   - `ItemsSource` = `ObservableCollection<ChatMessage>`; the `MarkdownView` reference rides on the item (demo-acceptable, keeps the streaming bubble directly reachable).
   - `DataTemplateSelector` (or two templates keyed on role) for user / assistant bubbles; typing indicator and error bubble as extra item kinds.
   - `ItemsUpdatingScrollMode="KeepLastItemVisible"` — reproduces the demo's unconditional follow-the-stream.
2. Coalesce `ContentHeightChanged` to ~one `ItemsUpdate` per frame while a stream is in flight (60 fps updates are known-janky in a virtualized list).
3. Keep the existing demo-side workarounds: the host `Grid` clamp of the 400 DIP minimum height, the 80 % fixed bubble width, the corner radii.
4. Verify live (maui-devflow): stream a long answer, scroll far up, scroll back down — an un-realized then re-attached `MarkdownView` must repaint correctly from its op list; autoscroll must follow the stream without jank.

## Where

- `src/Plugin.Maui.NTokenizers.Maui.App/ChatPage.xaml` / `ChatPage.xaml.cs` (`ChatScroll`/`ChatStack`, `AddUserBubble`/`AddAssistantBubble`/`AddTypingIndicator`/`AddErrorBubble`, `ScrollToBottom`).
- `src/Plugin.Maui.NTokenizers.Maui.App/ChatMessage.cs` (item model).
- Library context: `AGENTS.md` "Table rendering" (ops replay) and the 400 DIP note in `CoreViewBase`.
