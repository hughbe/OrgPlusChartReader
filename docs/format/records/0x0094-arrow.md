# `0x0094` Arrow

An arrowhead on one end of a line. A line can have one at each end.

| | |
|---|---|
| Length | 14 |
| Found in | `0x400C`, `0x4012`, `0x400E` |
| Status | program only |
| C# | `ArrowRecord` |

## Layout

| Offset | Type | Field |
|---|---|---|
| 0 | u16 | cb = 14 |
| 2 | u16[3] | 0 |
| 8 | u16 | **end**: 0 or 1 |
| 10 | u16 | 0 |
| 12 | u16 | **segment number**, as in [`0x0056`](0x0056-line.md) offset 6 |

The reader uses only offsets 8 and 12. The segment number is used only in a lines section, where the reader also requires cb to be at least 14.

## Which end

| Line | End 0 | End 1 |
|---|---|---|
| a drawn line | its first point, as drawn | the other end |
| a connector | at its start box ([`0x0055`](0x0055-connector.md) offset 2) | at its end box |
| a segment of a group's connecting lines | its upper end | its lower end |

In a lines section the segment number names the segment: 0 is the stem below the parent, and 1, 2, 3… the drops to each child. So end 1 on segment *n* puts a head on child *n*'s drop, pointing at the child.

How a head is drawn is in [arrowheads](../../rendering/connecting-lines.md#arrowheads).

## Versions

| | Microsoft's edition | Org Plus |
|---|---|---|
| a command to add arrowheads | none | `_PGSetArrow` |
| in a file | read, drawn and kept on save | written |

## Evidence

- End 0 is line flag `0x08` and end 1 line flag `0x10`.
- `Samples/Generated/Arrow` adds the records by edit to a drawn line and a connector, and has the program save them.
