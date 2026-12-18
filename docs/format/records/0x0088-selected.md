# `0x0088` Selected

Marks the box, line segment, connector or shape before it as selected.

| | |
|---|---|
| Length | 2 |
| Found in | `0x4007`, `0x400C`, `0x4012`, `0x400E` |
| C# | `SelectedRecord` |

## Layout

A single `u16`. What it holds depends on where the record is:

| Section | Value | Does the reader use it? |
|---|---|---|
| `0x400C` lines | the zero-based number of the selected segment | yes |
| `0x400E` shapes, `0x4012` connectors | the item's zero-based position in the program's drawing list, which connectors and shapes share | no: it selects the shape or connector most recently read |
| `0x4007` boxes | leftover data: always `0x24`, the cb of the `0x0051` written just before it | no: it selects the box most recently read |

For example, `Samples/Rectangle.opx` has `02 00` after its third shape.

Every open selects the drawing object read last, a shape or, when there are none, a connector, and no other. The program saves one `0x0088` after it, with its position: the count of shapes and connectors less 1. The selections of boxes and line segments are kept.

## Related

[`0x0FFD` GlobalInfo](0x0ffd-global-info.md) offset 24 counts the boxes that have this record. Selected lines and shapes aren't counted.

When a chart is [copied](../clipboard.md), the copied boxes and segments are marked selected in the copy.

## Evidence

- The program's saves of `Samples/Rectangle/Rectangle.opx` (five shapes: 4 after the last), `Samples/Layout/Text2.opx` (two shapes: 1), `Generated/Connector/BottomToBottom.opx` (one connector: 0), the same with its selection removed and a shape added (`Edition/SelectedDrawing`: 1 after the shape, none after the connector) and `Generated/Draw/Rectangle.opx` with its selection removed (0 after the shape). A box's `0x0088` inserted in `Generated/Picture/Paste1Bit.opx` is saved as it was (`test_the_open_selects_the_last_drawing_object`).
