# `0x0097` Anchor

Anchors a drawing shape to a box, so the shape moves with the box when the chart is laid out again.

| | |
|---|---|
| Length | 22 |
| Found in | `0x400E`, after the shape's other records |
| Status | program only |
| C# | `AnchorRecord` |

## Layout

| Offset | Type | Field |
|---|---|---|
| 0 | u16 | cb = 22 |
| 2 | u16 | the box's **group id** |
| 4 | u16 | the box's **number**, as in [`0x0050`](0x0050-box-index.md) |
| 6 | i32 | **x offset** of the shape's centre from the box's centre, view units |
| 10 | i32 | **y offset** of the shape's centre from the box's centre |
| 14 | i32 | the **box's width when it was anchored**: its drawn outline's width plus its border's outer width. 158 for a default box whose outline is 156 wide. |
| 18 | i32 | the box's height when it was anchored, measured the same way |

It can follow a shape of any type.

## What it does

An anchored shape is drawn with its centre at the box's centre plus the two offsets, whatever position its own [`0x0083`](0x0083-shape.md) stores.

The stored box size doesn't change the shape's size. It lets the program tell how much the box has grown since: when the shape lies clear of the box as it was, the box's growth moves it. The rule is in [anchored shapes](../../rendering/shapes.md#anchored-shapes).

## Saving

The program writes the offsets the shape was drawn at and the box's size now, not the values it read: the centre of the shape with its shadow's room, after it was [kept on the page](../../rendering/shapes.md#kept-on-the-page), less the centre of the box. `Samples/Generated/Draw/AnchoredLine` was added with an x offset of −251 against a width of 140, and was saved with −260 and 158.

## Reading

The reader checks the target:

| Problem | Result |
|---|---|
| a group id that doesn't exist | refused with code 11: "Unable to open file. You may be out of memory…" |
| a box number that isn't in the group | "The peergroup structure of this file is invalid." |

## Versions

| | Microsoft's edition | Org Plus |
|---|---|---|
| a command to anchor | none on its menus | anchors each selected shape to the current box; another command removes the anchor |
| in a file | read, honoured and saved | written |

The help file lists "anchored objects" among the Org Plus features that Microsoft Organization Chart drops when it opens an Org Plus chart.

## Evidence

The anchor command works on the selected shapes, skipping connectors (internal type 7), and anchors each to the current box.
