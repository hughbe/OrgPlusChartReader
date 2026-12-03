# `0x0054` BoxLayout

A box's stored size, and the spacing of the group it is in.

| | |
|---|---|
| Length | 20 |
| Found in | `0x4003` (the default), and `0x4007` for a box that differs from it |
| C# | `BoxLayoutRecord` |

## Layout

All in view units.

| Offset | Type | Field | Default |
|---|---|---|---|
| 0 | u16 | cb | 20 |
| 2 | u16 | 0 | ignored on read |
| 4 | u16 | 0 | ignored on read |
| 6 | u16 | **box width** | 180 (1¼ inch) |
| 8 | u16 | **box height** | 36 (¼ inch) |
| 10 | u16 | **gap from the parent box down to the joining line** | 22 |
| 12 | u16 | **gap from the joining line down to the group's boxes** | 22 |
| 14 | u16 | **horizontal gap between boxes** | 22 |
| 16 | u16 | **vertical gap between stacked boxes** | 14 |
| 18 | u16 | leftover data | Never written by the program; 22 in the samples. Ignored on read, though the writer does include it when it compares a box's record with the default. |

## What the values do

- **Offsets 6 and 8** size a box that has no text. A box with text is sized by its text instead, unless both of its sharing flags ([`0x0051`](0x0051-box.md) offsets 10 and 12) are clear, when these become its minimum size. See [box size](../../rendering/box-size.md).
- **Offset 10** is the gap from the bottom of the parent box to the group's joining line, and **offset 12** the gap from that line to the group's boxes. The group's extra drop ([`0x0042`](0x0042-group-layout.md) offset 6) is added. See [levels](../../rendering/rows.md#levels).
- **Offset 14** is the gap between neighbouring boxes, and between neighbouring branches, along a row.
- **Offset 16** is the gap between boxes that a style stacks in a column.

## A box's record sets its group's spacing

The record holds two things: a box part (offsets 6 and 8) and a group part (offsets 10–16).

- When reading, the box part goes to the box and the group part to the **box's group**. So the last box's record wins for the group.
- A group takes offset 10 from its **first box's own** record. The program writes 0 there for assistants and silent positions, so assistants hang closer to their parent than other boxes do ([assistants](../../rendering/assistants-and-co-managers.md)).

For some layout styles (internal 4, 9, 13, 14, 18, 19, 28 and 33) the program keeps a separate stacking gap. Offset 16 is then written from that value, and read into both.

## When it is written

For a box, only when it differs from the canvas default ([defaults](../structure.md#defaults)).

## Versions

| | Microsoft's edition | Org Plus |
|---|---|---|
| a way to change the spacing | none: no spacing dialog survives in its resources | `_PGSetSpace` |
| box size in `3DGOLD.OPS` | | 90 × 18 |

When the program opens a chart from another edition it resets all six spacing values (offsets 10–16, the separate stacking value and [`0x0020`](0x0020-page-info.md) offset 20) and reports "Change the spacing between boxes".

## Evidence

- The exported `_PGSetSpace` copies a spacing structure into exactly the group fields used here. It has no callers inside the program.
- The two layout routines are the column routine at `0x41D011` and the row routine at `0x421E72`. Neither uses the sixth spacing value.
