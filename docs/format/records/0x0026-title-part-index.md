# `0x0026` TitlePartIndex

Introduces one of the six parts of the chart title. The program calls the parts "titles and footers".

| | |
|---|---|
| Length | 2 |
| Found in | `0x4009` |
| C# | `TitlePartIndexRecord` |

## Layout

A single `u16`: the part's index, 0–5.

## The chart title section

The `0x4009` section always holds six parts. Each is:

```
0x0026  TitlePartIndex
0x0060  Text
[0x4010 Text style section]
```

The parts are two rows of three:

| Index | Part | Default alignment |
|---|---|---|
| 0 | left title | left |
| 1 | **centre title**: the chart's title, "Organization Chart Title" | centre |
| 2 | right title | right |
| 3 | left footer | left |
| 4 | centre footer | centre |
| 5 | right footer | right |

An unused part has empty text.

## Reading

A part index of 30 or more is ignored.

## Only part 1 works in Microsoft's edition

Microsoft's edition lays out only part 1. It gives every other part an empty rectangle, which leaves a text width of −8 once the insets are taken off.

- **Text in part 0, 2, 3 or 5 hangs the program** while it opens the chart: the word-wrap loop can never fit a character, so it measures the same text for ever.
- Text in part 4 is read and saved back but never drawn.

A writer must leave every part but 1 empty.

## Versions

| | Microsoft's edition | Org Plus |
|---|---|---|
| parts supported | 1 only | 🟡 all six |

When the program opens a chart from another edition it empties any part other than 1 that has text, and reports "Exclude some of your titles and footers". It does this only for other editions' charts, which is why a chart marked as its own with text in the wrong part hangs it.

## Evidence

- The title layout routine is at `0x4D3558`; [drawing the title](../../rendering/drawing.md#the-title) says where it puts each part.
- The word-wrap loop is at `0x4E7BE0`.
