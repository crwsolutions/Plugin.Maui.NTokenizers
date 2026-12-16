using CommunityToolkit.Mvvm.ComponentModel;

namespace Plugin.Maui.NTokenizers.AiChat.App.ViewModels;

/// <summary>
/// One chat bubble — a user prompt or an assistant answer, in any lifecycle state.
/// A streaming assistant reply is just another bubble: it starts <see cref="MessageStatus.Pending"/>,
/// owns the response <see cref="Stream"/> the moment the model's first word lands (its
/// templated <see cref="MarkdownView"/> reads it and captures the raw markdown itself),
/// and ends <see cref="MessageStatus.Completed"/> with the captured source as its
/// <see cref="Content"/> — or <see cref="MessageStatus.Failed"/> when the turn errored.
/// The bubble consumes that completion itself: the assistant template binds the view's
/// captured source and parse error straight into it (OneWayToSource string bindings —
/// the strings' arrival is the signal), so no view type crosses into the view model
/// and the page stays out of it.
/// </summary>
public partial class ChatBubbleViewModel : ObservableObject
{
    /// <summary>
    /// The bubble's shape, decided once at creation: a DataTemplate's root cannot be
    /// bound (the template has no binding context of its own), so the user and
    /// assistant variants are template-selector choices, not IsVisible branches.
    /// </summary>
    public BubbleKind Kind { get; init; }

    /// <summary>The raw markdown of the turn. For the assistant it is the source the
    /// control captured while streaming (set at completion); user prompts render as
    /// markdown too — what the user typed is what the model saw. On a failed turn it
    /// is the error message.</summary>
    [ObservableProperty]
    public partial string Content { get; set; } = string.Empty;

    /// <summary>The bubble's lifecycle state. The send gate keys on the last message
    /// being <see cref="MessageStatus.Completed"/> or <see cref="MessageStatus.Failed"/>.</summary>
    [ObservableProperty]
    public partial MessageStatus Status { get; set; } = MessageStatus.Completed;

    /// <summary>The live response stream the bubble's <see cref="MarkdownView"/> reads
    /// (assistant bubbles only): assigned once the model's first word lands, never
    /// replaced or cleared afterwards — the control's captured source is the bubble's
    /// content from then on.</summary>
    [ObservableProperty]
    public partial Stream? Stream { get; set; }

    /// <summary>The captured markdown the control hands over when its parse of the
    /// stream ends (assistant bubbles only, bound OneWayToSource): a plain string
    /// because by the time it arrives the parse is over — its arrival completes the
    /// bubble.</summary>
    [ObservableProperty]
    public partial string? ParsedSource { get; set; }

    /// <summary>The control's parse failure, handed over the same way: its arrival
    /// fails the bubble.</summary>
    [ObservableProperty]
    public partial string? ParseError { get; set; }

    /// <summary>True once the turn failed — drives the assistant template's error label.</summary>
    public bool IsFailed => Status == MessageStatus.Failed;

    /// <summary>True while the turn waits for the model's first word — drives the
    /// assistant template's ellipsis placeholder.</summary>
    public bool IsPending => Status == MessageStatus.Pending;

    /// <summary>True when the bubble holds settled markdown worth copying — drives
    /// the copy icon's visibility. A pending bubble has no content, a streaming one
    /// has not captured its source yet, and a failed one holds the error message,
    /// not an answer.</summary>
    public bool CanCopy => Status == MessageStatus.Completed;

    partial void OnStatusChanged(MessageStatus value)
    {
        OnPropertyChanged(nameof(IsFailed));
        OnPropertyChanged(nameof(IsPending));
        OnPropertyChanged(nameof(CanCopy));
    }

    // The strings' arrival is the completion signal — the control sets them only once
    // the parse has ended, so there is nothing to wait for. The binding pushes the
    // default (null) at attach; the status guard keeps that push (and anything after
    // the turn settled) from touching the bubble. A user prompt has no bindings and
    // never reaches here.
    partial void OnParsedSourceChanged(string? value)
    {
        if (value is not null && Status == MessageStatus.Streaming)
        {
            Complete(value);
        }
    }

    partial void OnParseErrorChanged(string? value)
    {
        if (value is not null && Status == MessageStatus.Streaming)
        {
            // The "Error: " prefix is the demo's.
            Fail($"Error: {value}");
        }
    }

    public static ChatBubbleViewModel User(string markdown) =>
        new() { Kind = BubbleKind.User, Content = markdown, Status = MessageStatus.Completed };

    public static ChatBubbleViewModel Assistant() =>
        new() { Kind = BubbleKind.Assistant, Status = MessageStatus.Pending };

    /// <summary>Seals a streamed answer: the captured markdown becomes the bubble's
    /// content (the view keeps rendering what it streamed — the template does not
    /// re-bind the text).</summary>
    public void Complete(string answer)
    {
        Content = answer;
        Status = MessageStatus.Completed;
    }

    /// <summary>Marks the turn failed with its error message.</summary>
    public void Fail(string error)
    {
        Content = error;
        Status = MessageStatus.Failed;
    }
}

public enum BubbleKind
{
    User,
    Assistant,
}

public enum MessageStatus
{
    /// <summary>Sent; waiting for the model's first word.</summary>
    Pending,

    /// <summary>The response stream is attached and the control is rendering it.</summary>
    Streaming,

    /// <summary>The parse reached end of stream; the content is the captured markdown.</summary>
    Completed,

    /// <summary>The turn errored; the content is the error message.</summary>
    Failed,
}