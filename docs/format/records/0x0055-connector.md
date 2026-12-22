# `0x0055` Connector

A line the user drew between two boxes. The program's interface calls it an "auxiliary line".

| | |
|---|---|
| Length | 26 |
| Found in | `0x4012` |
| C# | `ConnectorRecord` |

A connector is an elbow line with up to three movable middle segments. A box can have at most four. The records that may follow one, and style it, are listed in [the structure](../structure.md#connectors).

## Layout

| Offset | Type | Field | |
|---|---|---|---|
| 0 | u16 | cb | 26 |
| 2 | u16 | **from: box number** | The start box's [`0x0050`](0x0050-box-index.md) number. |
| 4 | u16 | **from: group id** | The start box's group ([`0x0041`](0x0041-group.md) offset 2). |
| 6 | u16 | **from: side** | Which edge of the start box the line leaves from. |
| 8 | u16 | **to: box number** | |
| 10 | u16 | **to: group id** | |
| 12 | u16 | **to: side** | |
| 14 | u32[3] | **segment offsets** | View units; 18, 18, 18 (1/8 inch) by default. |

## Sides

| Value | Side |
|---|---|
| 0 | any |
| 1 | left |
| 2 | top |
| 3 | right |
| 4 | bottom |

The order is that of a Windows `RECT`.

The record keeps the ends as they were drawn, start first, and any pair of sides can be stored. Before drawing, the program swaps the ends so that the higher-priority side comes first: top, bottom, left, right, any.

## Segment offsets

Each value places one of the connector's movable segments: it is that segment's distance from the edge it is measured from. The first is how far the line runs out from the start box before its first bend. Dragging a segment's handle changes its value.

How the three offsets become a route is in [connectors](../../rendering/connectors.md).

## Drawing one

The connector tool runs a connector from any side of one box to any side of another, both ways round. A box holds at most four connectors, whatever their sides, and a connector can't run from a box to itself: the program refuses those ("Drag FROM the edge of one box TO the edge of another box…"), so it never writes one. A new connector is routed as the program paints the chart, which sets its segment offsets ([connectors](../../rendering/connectors.md#routing-sets-the-offsets)). It is followed by a [`0x0056`](0x0056-line.md) line, dotted, 2 thick and black. With a [colour palette](0x0090-color-palette.md#when-it-is-written), the line takes the palette's third entry.

## Reading

- The reader looks for each box number in the group named beside it, and refuses the file if it isn't there: "The peergroup structure of this file is invalid."
- In a file with a [`0x0FFC`](0x0ffc-print-time-code.md) record in its global info section, a segment offset of 0 is replaced by 10.

## Versions

Older files, marked by `0x0FFC`, may store segment offsets of 0, meaning "not set".

## Evidence

- In memory a connector is a drawing object of internal type 7, kept in the same list as the drawing shapes.
- The angled-line tool is the exported `DP_AnglHandler`. The connector handle routine is at `0x455322`.
- In the samples, `Connectors/Co6` runs from box 1's right side to box 5's right side. `Samples/Generated/Connector` has every pair of sides, same sides both ways, and the two refusals (`ItselfRefused`, `FifthRefused`).
- A box entry keeps four connector slots (`sideObject`). `0x447452` gives the end a free slot, or refuses the end when all four hold connectors or the end is the box the connector starts from. `0x4A5E36` then says message `0x28`. The tool's mouse-down (`0x4A57DC`) takes the start box and side through `0x455322` and `0x44EC7F`; the side comes from where in the box the button is pressed (`0x44EBA1`). The connector is made by `0x44803B` with type 7 and `DP_AnglHandler` message `0xB` (`0x44E20C`), which sets the line's pattern to dotted (in memory 2) and its thickness to 2.
