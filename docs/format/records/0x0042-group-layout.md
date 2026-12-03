# `0x0042` GroupLayout

How a group's boxes are arranged, and where its lines run.

| | |
|---|---|
| Length | 18 |
| Found in | `0x4006`, after the group's `0x0041` |
| C# | `GroupLayoutRecord` |

## Layout

| Offset | Type | Field | |
|---|---|---|---|
| 0 | u16 | cb | 18 |
| 2 | u32 | a stored position | View units; 0. Kept and written back, but the layout never uses it, [even when offset 16 says it should](#stem-position). |
| 6 | u32 | **extra drop** | View units; 0. Added to the vertical distance between the parent box and the group, on top of the two gaps in [`0x0054`](0x0054-box-layout.md). |
| 10 | u16 | segment count | The number of segments the group's connecting lines are drawn with, which is the number of entries the following `0x400C` [lines section](../structure.md#the-lines-section) can have. The program works it out again when it lays the chart out, so the reader ignores it. |
| 12 | u16 | **layout style** | A [layout style](../layout-styles.md) code. |
| 14 | u16 | layout style of the assistant part | The reader uses this for an assistant group and offset 12 for an ordinary one. The program writes the same value in both. |
| 16 | u16 | **stem position** | Where the line from the parent box meets the group. |

## Stem position

| Value | The stem comes down |
|---|---|
| 0 | at the centre (the default) |
| 1 | at the first box |
| 2 | at the last box |
| 3 | treated as 0 |
| `0xFFFF` | at a fixed place near the last box |

`0xFFFF` was meant to put the stem at the position in offset 2, kept between the first and last boxes. In the 1995 build offset 2 is only copied and written back, and the stem always comes down 21 units left of the last box's outline. See [rows](../../rendering/rows.md#stem-position).

Org Plus offers stems 1 and 2 as variants of its styles. Microsoft's edition has no menu item for them.

## Values seen

| Field | Samples |
|---|---|
| segment count | `0x08`, `0x0D`, `0x11` |
| layout style | 0, 3, 25 |
| stem position | 0 |

## Versions

🟡 Offset 2 is probably used by Org Plus: Microsoft's edition stores it but nothing reads it.

## Evidence

- The row layout routine at `0x421E72` applies the stem position.
- The exported `_PGSetBranchID` resets offsets 2 and 6 to 0 whenever a group's style changes. It sets the stem position for only two styles, those written as file codes 5 and 18: to 1 when the group's previous style was one of three particular styles, and otherwise to 0.
- Commands 340 and 350, which aren't on the menu, apply style 0 with stems 1 and 2; 342 and 352 do the same for style 1.
