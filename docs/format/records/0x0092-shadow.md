# `0x0092` Shadow, `0x0093` LineShadow and `0x0096` ChartFrameShadow

A shadow: its type, its offsets and its two colours. The three records share one layout.

| | `0x0092` Shadow | `0x0093` LineShadow | `0x0096` ChartFrameShadow |
|---|---|---|---|
| Shadow of | a box or drawing shape | a line | the [chart frame](0x0053-border.md#the-chart-frame) |
| Length | 16 | 16 | 16 |
| Found in | `0x4003` (default), `0x4007`, `0x400E` | `0x4003` (default), `0x4006`, `0x4012`, `0x400E` | `0x4003` |
| C# | `ShadowRecord` | `ShadowRecord` | `ShadowRecord` |

`0x0093` is written alongside a [`0x0056` Line](0x0056-line.md): for the canvas default, and for a group, connector or drawn line whose shadow differs from that default.

## Layout

| Offset | Type | Field | |
|---|---|---|---|
| 0 | u16 | cb | 16 |
| 2 | u16 | **shadow type** | [Below](#shadow-types). `0x0093` uses [different codes](#line-and-text-shadow-codes). |
| 4 | i16 | **vertical offset** | View units. Positive is down. |
| 6 | i16 | **horizontal offset** | View units. Positive is right. |
| 8 | RBG4 | **shadow colour** | The flag byte is always 0. |
| 12 | RBG4 | **secondary colour** | The highlight of types 5–9. White in the samples. |

## Shadow types

For `0x0092` and `0x0096`. (h, v) are the record's offsets.

| Type | Name | What it is | Edges it has |
|---|---|---|---|
| 0 | none | | none |
| 1 | drop shadow | a filled copy of the box moved by (h, v) | the side h points to and the side v points to |
| 2 | block | stepped outlines, so the box looks extruded | as type 1 |
| 3 | tapered | stepped outlines that narrow, up or down | top or bottom only, by the sign of v |
| 4 | flared | stepped outlines that widen, up or down | left, right, and top or bottom |
| 5 | raised | stepped outlines in the shadow colour towards (+h, +v) and in the secondary colour the other way | all four |
| 6 | sunken | as 5 with the two colours swapped | all four |
| 7 | raised frame | a bevelled frame round the box | all four |
| 8 | sunken frame | as 7 with the two colours swapped | all four |
| 9 | outline | a copy of the border moved by (h, v) | as type 1 |

The secondary colour colours the outlines stepped towards (−h, −v) for types 5 and 7, and towards (+h, +v) for 6 and 8. For type 9 it colours a double border's inner line. Types 1–4 don't use it.

How each is drawn is in [shadows](../../rendering/drawing.md#shadows), and the room each reserves round its box in [what a box occupies](../../rendering/reach.md#the-room-a-shadow-reserves).

**Reading.** The reader accepts 0–9 and turns anything else into 9.

## The Shadow menu

Boxes > Shadow offers eight presets. Each also sets the border's [shadow summary](0x0053-border.md#shadow-summary).

| Menu item | Type | Offsets (v, h) | Summary | Edges | |
|---|---|---|---|---|---|
| 1 | 0 | 0, 0 | 0 | none | |
| 2 | 1 | 4, −4 | 92 | left, bottom | drop |
| 3 | 2 | 4, −4 | 91 | left, bottom | block |
| 4 | 3 | 4, 4 | 81 | bottom | tapered |
| 5 | 4 | 4, 4 | 111 | left, right, bottom | flared |
| 6 | 1 | 4, 4 | 102 | right, bottom | drop |
| 7 | 2 | 4, 4 | 101 | right, bottom | block |
| 8 | 3 | −4, 4 | 41 | top | tapered |

The 3D Gold style file has one more: type 7 with offsets (2, 2) and a summary of 152.

## Line and text shadow codes

`0x0093` offset 2 and [text-style](0x0061-text-style.md) property `0x0E` use their own codes for the program's five internal line-shadow types:

| Written | Internal type |
|---|---|
| 0 | 0 |
| 1 | 1 |
| 2 | 2 |
| 7 | 3 |
| 8 | 4 |

**Reading `0x0093`.** 1 and 2 are themselves, 7 and 8 become internal types 3 and 4, and 3–6 and anything above 8 become type 1.

How a line's shadow is drawn is in [line shadows](../../rendering/connecting-lines.md#line-shadows).

## Versions

| | Microsoft's edition | Org Plus and the later build |
|---|---|---|
| shadow types on the menu | 0–4 | 🟡 all ten |
| types 5–9 | drawn when a file has them | |
| chart frame | no command | 🟡 supported |

`3DGOLD.OPS` uses type 7, and text boxes saved by the later build use the stepped types.

## Evidence

- Types 1–4 and 9 are drawn by the shadow painter at `0x42F614`, and types 5–8 by the border painter at `0x43006B`. The type names describe what those painters draw; the program has no names for them.
- The menu's command ids are `0x641`–`0x648`.
- The samples in `Samples/Shadow` have types 0–4 with the offsets and summaries in the menu table.
