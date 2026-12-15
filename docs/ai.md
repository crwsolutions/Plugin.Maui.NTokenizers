---
layout: default
title: "AI Example"
---

# AI Chat Stream Example

This page demonstrates how to use Plugin.Maui.NTokenizers with AI chat clients, particularly for handling streaming responses from language models. This is especially useful when working with AI frameworks like **Microsoft.Extensions.AI**.

## Overview

NTokenizers excels at processing real-time tokenized data from AI models, enabling efficient handling of streaming responses and chat conversations without buffering entire responses. `MarkdownView` renders the answer as the model produces it — paragraphs, code blocks and tables grow while the tokens land.

## The pattern

1. Convert the chat client's streaming chunks into a `Stream` (`System.IO.Pipelines.Pipe`).
2. Assign that stream to the assistant bubble's `MarkdownView`.
3. Take the raw markdown for your conversation history from the view's `CapturedSource` — bind it `OneWayToSource`; its arrival is the parse's completion signal.

No buffer in between: the raw markdown is both the rendered answer and the next-turn history entry.

## Converting Chat Client Response Chunks to a Stream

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

1. **Create a Pipe**: `System.IO.Pipelines.Pipe` is a high-performance, async-friendly pipe for streaming data.
2. **Start a background pump**: it consumes the AI's streaming response.
3. **Write chunks**: each text chunk is encoded to UTF-8 bytes and written to the pipe's writer.
4. **Complete the pipe**: when the response is finished — or faulted, so the error surfaces through the view's `CaptureError` instead of reading as a finished answer.
5. **Return as Stream**: the pipe reader's stream is what `MarkdownView` consumes.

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
```

The repo's **AiChat.App** demo carries the full page: one MVVM chat page talking to a local llama.cpp server through a Microsoft.Extensions.AI chat client, with a pending-bubble `TypingDots` placeholder until the first chunk lands.

## Why Use Pipes?

Using `System.IO.Pipelines.Pipe` provides several benefits:

- **High Performance**: Pipes are designed for high-throughput, low-allocation scenarios.
- **Backpressure Handling**: Automatically handles backpressure when the consumer is slower than the producer.
- **Async-Friendly**: Built for async/await patterns.
- **Memory Efficient**: Minimizes memory allocations during streaming.
