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

## Related

[`0x0FFD` GlobalInfo](0x0ffd-global-info.md) offset 24 counts the boxes that have this record. Selected lines and shapes aren't counted.

When a chart is [copied](../clipboard.md), the copied boxes and segments are marked selected in the copy.
