---
layout: default
title: "AI Example"
---

# AI Chat Stream Example

This page demonstrates how to use Plugin.Maui.NTokenizers with AI chat clients, particularly for handling streaming responses from language models. This is especially useful when working with AI frameworks like **Microsoft.Extensions.AI**.

[▶ See it in action on YouTube](https://www.youtube.com/shorts/FJ9B4je4n3E)

## Overview

NTokenizers excels at processing real-time tokenized data from AI models, enabling efficient handling of streaming responses and chat conversations without buffering entire responses. `MarkdownView` renders the answer as the model produces it — paragraphs, code blocks and tables grow while the tokens land.

## The pattern

1. Convert the chat client's streaming chunks into a `Stream` (`System.IO.Pipelines.Pipe`).
2. Assign that stream to the assistant bubble's `MarkdownView`.
3. Take the raw markdown for your conversation history from the view's `CapturedSource` — bind it `OneWayToSource`; its arrival is the parse's completion signal.

No buffer in between: the raw markdown is both the rendered answer and the next-turn history entry. The model must see what it generated as markdown, not as rendered output — storing anything else in the history degrades the conversation on every following turn.

![AiChat.App on Android: a streamed answer rendering markdown live — headers, formatting, nested lists and inline code inside the assistant bubble](assets/screenshot-chat.png)

*The AiChat.App demo on Android: the assistant bubble is a `MarkdownView` rendering the answer while it streams.*

## Converting Chat Client Response Chunks to a Stream

`IChatClient.GetStreamingResponseAsync` yields an `IAsyncEnumerable<ChatResponseUpdate>` — a sequence of text chunks, not a `Stream`. NTokenizers reads a `Stream`, so `System.IO.Pipelines.Pipe` bridges the two: the producer writes bytes into `pipe.Writer`, and the consumer reads them back through `pipe.Reader.AsStream()`.

```csharp
using Microsoft.Extensions.AI;
using System.IO.Pipelines;
using System.Text;

public static Stream GetChatResponseStream(
    IChatClient chatClient,
    IList<ChatMessage> history,
    CancellationToken cancellationToken)
{
    var pipe = new Pipe();

    _ = Task.Run(async () =>
    {
        try
        {
            await foreach (var chunk in chatClient.GetStreamingResponseAsync(history, null, cancellationToken))
            {
                if (!string.IsNullOrEmpty(chunk.Text))
                {
                    await pipe.Writer.WriteAsync(Encoding.UTF8.GetBytes(chunk.Text), cancellationToken);
                }
            }
        }
        catch (Exception ex)
        {
            // A failure completes the pipe with the exception: the parse rethrows it
            // and the view reports it through CaptureError.
            await pipe.Writer.CompleteAsync(ex);
            return;
        }

        await pipe.Writer.CompleteAsync();
    });

    return pipe.Reader.AsStream();
}
```

### How It Works

1. **Create a Pipe**: `Pipe` is a shared, ordered buffer built for exactly this producer/consumer shape: async-friendly, backpressure-aware and low on allocations. The producer can only hand over what the model has produced so far, and the consumer follows it chunk for chunk — the render starts on the first chunk and tracks the model to the end.

2. **Start the pump in a background task**: the chat client consumption runs in parallel with rendering. That ordering is the whole point — if you generated the answer into the pipe first and only then assigned the stream, the buffer would hold the finished text and you would lose the streaming effect entirely.

3. **Write chunks**: each `chunk.Text` is a delta, usually a few tokens. Encode it as UTF-8 and write it into the pipe's writer — the view decodes UTF-8 by default (its `Encoding` bindable overrides that, but keep the pump on the same encoding).

4. **Complete the pipe — including the failure path**: `CompleteAsync()` tells the reader the stream is over. Without it NTokenizers reads until the end of stream, which never comes: `IsStreaming` stays true, `CapturedSource` never arrives and the bubble spins forever. And when the chat client throws — server down, model gone, network dropped — complete the pipe *with the exception*: the parse rethrows it and the view surfaces it through `CaptureError`. A pump without the `catch` turns a failed answer into a silently finished one.

5. **Return as Stream**: `pipe.Reader.AsStream()` is what `MarkdownView` consumes.

## Wiring it to the view

```xml
<ScrollView>
    <md:MarkdownView Stream="{Binding AnswerStream}"
                     CapturedSource="{Binding Answer, Mode=OneWayToSource}" />
</ScrollView>
```

```csharp
// ViewModel: send a turn, then hand the stream to the bubble
AnswerStream = await chatService.StreamAsync(history, cancellationToken);
// When the parse ends, Answer holds the raw markdown — append it to history.
// On a fault, CaptureError carries the message instead.
```

The completion signal is the `CapturedSource` string's arrival: nothing is awaited, and a `OneWayToSource` binding delivers it straight into the view model. Two edge behaviors to know: assigning a new `Stream` mid-parse cancels the in-flight one (a cancelled parse reports *nothing* — neither source nor error, so don't read "no signal" as a failure), and a fault flips `IsStreaming` false and sets `CaptureError`.

The control sizes itself to its content and grows vertically, so the parent `ScrollView` does the scrolling; `ContentHeightChanged` is the follow-the-stream cue for sticky-bottom autoscroll.

## Providers

`IChatClient` is the provider-agnostic abstraction from Microsoft.Extensions.AI — the pattern above never knows which backend it talks to. The [overview of AI in .NET on Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/ai/) lists the supported providers and where to start with each. Any server that speaks the OpenAI protocol works with the same registration — llama.cpp included (it requires an API key value but ignores it, so a dummy key is valid).

## Why Use Pipes?

The pipe shape matches the traffic of a chat response:

- **Bursty writes**: a model emits a small sentence, then a whole code block at once — pipes handle both without tuning.
- **Silence between chunks**: the model can think for seconds without producing tokens; the pipe stays open and the consumer simply waits on it.
- **Backpressure**: when the renderer is slower than the model, `pipe.Writer.WriteAsync` applies backpressure instead of letting a buffer grow unbounded.
- **Low allocations**: pipes are designed for high-throughput, minimal-allocation streaming, which matters when a chunk arrives every few milliseconds.

## Run It Yourself

The repo's [AiChat.App](https://github.com/crwsolutions/Plugin.Maui.NTokenizers/tree/main/src/Plugin.Maui.NTokenizers.AiChat.App) carries the full page: one MVVM chat page with a pending-bubble `TypingDots` placeholder until the first chunk lands, follow-the-stream autoscroll, and the assistant bubble that *is* a `MarkdownView` whose `CapturedSource` becomes the conversation history.

To point it at your own server, edit the endpoint, model and key in `MauiProgram.cs`:

```csharp
var endpoint = "http://localhost:8080/v1/"; // any OpenAI-protocol server
var modelId = "dummy";
var key = "dummy"; // llama.cpp requires one, value ignored
```

Notes from running it:

- The Android manifest allows plain HTTP (`usesCleartextTraffic`) for local servers — drop it for a real HTTPS provider.
- From inside the Android emulator, the host's `localhost` is `10.0.2.2`.
- On Windows, Enter sends and Shift+Enter inserts a newline.

Check the [Markdown View](/Plugin.Maui.NTokenizers/markdown) page for the full `MarkdownView` API — `Text`, `Stream`, `Encoding`, styling and the capture properties.