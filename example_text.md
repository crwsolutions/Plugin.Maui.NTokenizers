This is an *example* text.

---

# Prose

Typeface: the body runs in the proportional font, while `this text runs in the monospace font` uses the monospace family.

## **Inline** *decorations*

Water is H~2~O, the 14^th^ century brought ++new++ ideas, ==marked passages== stand out, and ~~struck~~ words are gone.

## Wrapping

A word wider than the whole line breaks mid-word at the wrap boundary — `overflow-wrap: anywhere`
semantics — instead of running off the canvas edge; every fragment keeps the link target and rides
the wrap facts of the line it lands on.

A bare autolink <https://example.com/probe/qwertyuiopasdfghjklzxcvbnm0123456789qwertyuiopasdfghjklzxcvbnm0123456789qwertyuiopasdfghjklzxcvbnm0123456789qwertyuiopasdfghjklzxcvbnm0123456789> breaks like prose.
So does a [qwertyuiopasdfghjklzxcvbnm0123456789qwertyuiopasdfghjklzxcvbnm0123456789qwertyuiopasdfghjklzxcvbnm0123456789qwertyuiopasdfghjklzxcvbnm0123456789qwertyuiopasdfghjklzxcvbnm0123456789](https://example.com/probe) labelled link,
inline code `qwertyuiopasdfghjklzxcvbnm0123456789qwertyuiopasdfghjklzxcvbnm0123456789qwertyuiopasdfghjklzxcvbnm0123456789qwertyuiopasdfghjklzxcvbnm0123456789qwertyuiopasdfghjklzxcvbnm0123456789`,
a verbatim <div class="qwertyuiopasdfghjklzxcvbnm0123456789qwertyuiopasdfghjklzxcvbnm0123456789qwertyuiopasdfghjklzxcvbnm0123456789qwertyuiopasdfghjklzxcvbnm0123456789"> tag,
and a plain word Qwertyuiopasdfghjklzxcvbnm0123456789Qwertyuiopasdfghjklzxcvbnm0123456789Qwertyuiopasdfghjklzxcvbnm0123456789Qwertyuiopasdfghjklzxcvbnm0123456789.

Pre-formatted content — fenced code and table cells — keeps its unsplit overflow instead.

## Emojis and replacements

Emojis render as real glyphs when the registry knows them — :alien: and :ok_hand: do — and fall back to their shortcode text otherwise, like :avocado:.

Typographic replacements arrive pre-replaced: (c) turns into ©, (r) into ®, (tm) into ™, (p) into §, and +- into ± — while (x) stays just text.

## Lists

1. **Bold** opening. The first ordered item carries a sentence long enough to wrap across several lines, with *italic emphasis* in the middle and a little `inline code` near the end, so the mixed-font runs share the same baseline.
99. Second item, short.
    - A nested unordered item continues the ordered one, with its own *emphasis* and a sentence that wraps on the narrower gutter.
    - Another nested item.
      1. A deeply nested ordered item, *and* with **bold** inside.
      2. The second deep item keeps going and going, until the line runs out of room and wraps onto a line of its own.
100. Back to the outer level, where the sentence is long enough to wrap: Lorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor incididunt ut labore et dolore magna aliqua.

- Unordered lists use the same marker gutter, without numbers.
- Items nest as well:
  - This item nests inside the unordered list, and its text is long enough to wrap too, so the gutter stays aligned across the wrapped lines.
  - And a nested item under that one:
    - Deeply nested bullet.

## Quotes

> A quoted paragraph with a nested quote beneath it.
>
>> Nested quoted text, *italic* inside, short enough to stay on one line.
>
> Some last line

### Quotes with lists and code

> A quoted paragraph with a list inside:
>
> 1. The first quoted item, with *emphasis* and enough text to wrap on the quoted width.
> 2. The second quoted item.
>    - A nested bullet continues the quoted item.
>    - Another one, so the list keeps one continuous bar.
> 3. Back to the outer list level inside the quote.

> A quote with code:
>
> ```
> this is code inside a blockquote
> ```

## Footnotes

Footnotes: see the note[^demo] for details — the reference renders as superscript text.

[^demo]: A footnote definition renders under a short rule, in the footnote color, and its content can span multiple lines.

## Callout containers

::: info
Info
:::

::: tip
Tip
:::

::: important
Important
:::

::: warning
Proceed with care — this block is only a demonstration, but the warning box behaves like any other block: it wraps its text across as many lines as it needs, with **bold**, *italic* and a little `inline code` along the way, and keeps the accent bar and the tinted background continuous over every one of them.

A second paragraph stays inside the same box. The blank line between the paragraphs adds the usual paragraph separation, but it never breaks the band — one container is always one box, from its first line to its last.
:::

::: error
This is not good
:::

::: unknown
This is unknown
:::

::: note
A container with rich content — **bold**, *italic* and `code` — and a nested container inside it:

::: warning
The nested warning keeps its own box within the outer one.
:::

:::

# Code

## Indented Code

Four spaces of indentation make a code block. It renders as a pre block — monospace, no decoration — with the whitespace preserved, including a nested indentation:

    fn main() {
        println!("Hello, indented world!");
    }

## Fenced Code

A fenced block carries its language on the opening fence: the block below highlights the four semantic roles — keyword, string, comment, number — under a header strip that shows the language name and a copy button. A fence without a language — like the one in the earlier code quote — falls back to the plain pre block:

```csharp
// A fenced C# block: keywords, strings, comments and numbers carry color.
public static string Greet(string name)
{
    const int limit = 42;
    var greeting = name.Length > limit ? "too long" : "hello";
    return $"{greeting}, {name}!";
}
```

Ascii

```ascii
12345678901234567890123456789012345678901234567890123456789012345678901234567890
         1         2         3         4         5         6         7         8
```

## Raw `HTML`

### Inline HTML

Inline HTML passes through as raw markup: a <br /> or a <kbd>Ctrl</kbd> inside a paragraph renders in monospace with its own accent color - tags are markup, not prose. Inside `inline code` like `<br />` the markup stays literal code. Even an HTML comment <!-- like this --> and a processing instruction <?goes?> take the same path.

#### Block-level HTML

<html>
  <head>
    <title>HTML in Markdown</title>
  </head>
  <body>
    <p>Paragraphs are preserved, and the HTML is rendered as-is.</p>
  </body>
</html>

# Links, images and tables

## Links

Links render in the link color with an underline: a [labeled link](https://example.com), an autolink <https://example.org> and an email <mailto:hello@example.com>. A label long enough to wrap onto another line keeps its underline and its click target on every line it lands on.

## Images

Images render as a clickable link fallback — a fixed marker plus the label, with the URL on the click target. An inline ![sunset](https://example.com/images/sunset.png) sits inside a paragraph, and a block-level one stands on its own line below:

![A mountain lake](https://example.com/images/lake.png)

Sizes flow from the `=WxH` metadata when an image fetch mode is on — a sized inline ![a sized sunset](https://example.com/images/sunset.png =60x40) fits inside the text, and a sized block image stands on its own line below:

![A sized lake](https://example.com/images/lake.png =240x120)

The label falls back when the alt is empty — a missing alt ![](https://example.com/images/no-alt.png) and a whitespace-only alt ![ ](https://example.com/images/ws-alt.png) both render the URL — and the title is the next fallback: ![](https://example.com/images/titled.png "A title labels an alt-less image"). A very long URL label wraps like any link: ![](https://example.com/images/a-very-long-image-path-that-wraps/across/several/lines/the/click/target/stays/on/each/fragment.png)

> A quoted image keeps the quote geometry: ![in a quote](https://example.com/images/quoted.png)

- A list item with an image: ![in a list](https://example.com/images/listed.png)
- Inside `inline code` the image notation stays literal: `![literal](https://example.com/images/literal.png)`

## Tables

A table needs a leading `|` — the tokenizer only fires on lines that start with one.
Column alignment comes from the separator row (`:---` left, `:---:` center, `---:` right),
the header row is bold on a tinted background, body rows stripe, and cells carry inline
markup: `code`, **bold** and [links](https://example.com/table) stay clickable.

| Left-aligned | Centered | Right-aligned |
|:-------------|:--------:|--------------:|
| plain cell   | `code`   | 1             |
| **bold**     | *italic* | 22            |
| [a link](https://example.com/table) | mixed **bold** and `code` | 333 |
| a cell whose content is long enough to wrap onto more than one line, so the column keeps its width and the text re-flows inside it | x | 4444 |

##### Heading Five

Level five sits just above body size — small enough to read as a caption.

###### Heading Six

The smallest heading closes the sample. This is the end.
