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

## Same-side connectors

When both ends use the same side, the program only draws the connector outward: left to left must run from a box to one further left, and right to right to one further right. Drawn the other way it is refused ("Drag FROM the edge of one box TO the edge of another box…"), so the program never writes one.

## Reading

- The reader looks for each box number in the group named beside it, and refuses the file if it isn't there: "The peergroup structure of this file is invalid."
- In a file with a [`0x0FFC`](0x0ffc-print-time-code.md) record in its global info section, a segment offset of 0 is replaced by 10.

## Versions

Older files, marked by `0x0FFC`, may store segment offsets of 0, meaning "not set".

## Evidence

- In memory a connector is a drawing object of internal type 7, kept in the same list as the drawing shapes.
- The angled-line tool is the exported `DP_AnglHandler`. The connector handle routine is at `0x455322`.
- In the samples, `Connectors/Co6` runs from box 1's right side to box 5's right side. `Samples/Generated/Connector` has every pair of sides, and two recipes that record the refusal.
