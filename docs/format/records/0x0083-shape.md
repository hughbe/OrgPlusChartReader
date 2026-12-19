# `0x0083` Shape

Starts a drawing shape and gives its type and rectangle. The program calls a shape a "free object".

| | |
|---|---|
| Length | 22 |
| Found in | `0x400E` |
| Required | before any other shape record: "File has a bad free object format." |
| C# | `ShapeRecord` |

The records that follow, by type, are in [the structure](../structure.md#drawing-shapes).

## Layout

| Offset | Type | Field | |
|---|---|---|---|
| 0 | u16 | cb | 22 |
| 2 | u16 | **shape type** | [Below](#shape-type). |
| 4 | u32 | **top** | |
| 8 | u32 | **left** | |
| 12 | u32 | **right** | |
| 16 | u32 | **bottom** | |
| 20 | u16 | flag | For a line, which diagonal of the rectangle is drawn. For a picture, see [below](#the-flag). 0 otherwise. |

**The fields are edges, not a position and a size.** A horizontal line has `top = 486, bottom = 488`; a vertical one has `left = 1011, right = 1013`.

## Shape type

| Value | Shape | |
|---|---|---|
| 1 | rectangle | |
| 2 | text box | |
| 3 | horizontal line | |
| 4 | vertical line | |
| 5 | free (diagonal) line | |
| 6 | picture | program only: what pasting a device bitmap (`CF_BITMAP`) makes, stored as [`0x0081` and `0x0082`](0x0081-0x0082-bitmap.md) |
| 7 | connector | never written here: connectors go in `0x4012` as [`0x0055`](0x0055-connector.md) |
| 8 | picture | program only: what pasting a packed bitmap (`CF_DIB`) makes |

Types 6 and 8 share their editing code.

## The flag

| Shape | Offset 20 |
|---|---|
| free line | 0: from the top left to the bottom right. 1: from the bottom left to the top right. |
| picture (type 8) whose data is of kind 1 ([`0x0085`](0x0085-picture-data.md) offset 6) | 1 |
| anything else | 0 |

## What the rectangle is

The file holds the shape's own geometry. In memory the program's rectangle is larger, and the writer shrinks it:

| Type | Removed when writing |
|---|---|
| lines (3, 4) | the allowance for arrowheads and the line's shadow |
| text boxes and pictures (2, 6) | the border widths and shadow edges |
| rectangles (1) | nothing |
| data pictures (8) | nothing, though the open grew it as it grows a type 6 picture, so it is saved larger each time ([pictures](../../rendering/shapes.md#pictures)) |

The writer goes through the shapes from the last drawn to the first. For each it writes `0x0083`; for types 1, 2, 6 and 8 the border and shadow ([borders](../../rendering/shapes.md#borders)), the fill and, for a text box, its text, or a picture's data; for a line, `0x0056` and its shadow only where they differ from the canvas default line, then its arrowheads; then the anchor, and `0x0088` when the shape is selected.

How each type is drawn from its rectangle is in [drawing shapes](../../rendering/shapes.md).

## Minimum size

The loader checks each shape's rectangle in memory:

| Shape | Rule |
|---|---|
| rectangle | under 10 wide or tall: **the file doesn't open** |
| horizontal line | under 10 wide: the file doesn't open |
| vertical line | under 10 tall: the file doesn't open |
| free line | under 10 one way: made 10 that way, by moving its right or bottom, and saved so. Under 10 both ways: refused. |
| text box, picture, connector | not checked |

For a line without arrowheads or shadows the rectangle in memory is the stored one, so the limit applies to the stored edges.

No message is shown for the refusal. In the harness the open then fails on a bad memory read.

Drawing a free line with the mouse makes it at least 10 each way too.

## Evidence

- The shape writer is `0x46C36C`. It skips type 7, subtracts the border widths and room for types 2 and 6, adjusts lines for their arrowheads, and sets offset 20 to the free-line flag for type 5 and the picture's class flag for type 8, 0 otherwise. Lines go through `0x46D162` when `0x46F6D2` finds them different from the default, their shadows when `0x46C147` does, and arrowheads through `0x46C167`; the anchor through `0x46C217`.

- The loader's check is at `0x44803B`; the mouse's at `0x448F0C`.
- Measured at 9 and 10: `Samples/Generated/Draw/LineThin` and `LineShallow`, and `Harness/tests/test_findings.py`.
- The line flag is shape flag `0x04`. A picture's flag is 1 for a type 8 picture of class `0x6D`.
