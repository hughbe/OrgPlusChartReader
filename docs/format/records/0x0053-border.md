# `0x0053` Border and `0x0095` ChartFrameBorder

A border: its thickness, shape, line style and colour. `0x0053` is the border of a box or drawing shape, or the canvas default. `0x0095` has the same layout and is the border of the **chart frame**.

| | `0x0053` Border | `0x0095` ChartFrameBorder |
|---|---|---|
| Length | 16 | 16 |
| Found in | `0x4003` (default), `0x4007`, `0x400E` | `0x4003` |
| C# | `BorderRecord` | `BorderRecord` |

## Layout

| Offset | Type | Field | |
|---|---|---|---|
| 0 | u16 | cb | 16 |
| 2 | u16 | **border style** | [Below](#border-style). |
| 4 | u16 | **box shape** | 0 rectangle, 1 rounded rectangle, 2 octagon. [Below](#box-shape). |
| 6 | u16 | shadow summary | A summary of the [`0x0092`](0x0092-shadow.md) that follows, kept for older readers. [Below](#shadow-summary). |
| 8 | u16 | **line style** | 1 solid, 3 dotted, 4 dashed ([line styles](0x0056-line.md#line-style)). |
| 10 | RBG4 | **border colour** | The flag byte is always 0. |
| 14 | u16 | border colour `HH` | 0, or 9 on a shape drawn since the chart was opened. Ignored on read, so a chart opened and saved again holds 0. |

The program's exported name for a border's line style is the "border pattern".

## Border style

A border is up to two lines: an outer line, a gap and an inner line, each with a width in view units. A double border's gap is always 2.

| Value | Outer | Gap | Inner | |
|---|---|---|---|---|
| `0x00` | – | – | – | no border |
| `0x01` | 2 | – | – | 1 pt single (the default) |
| `0x0A` | 1 | – | – | hairline |
| `0x0C`, `0x0D`, `0x0E` | 4, 6, 8 | – | – | 2, 3, 4 pt single |
| `0x16`, `0x17`, `0x18` | 4, 6, 8 | 2 | 2 | double, thick line outside |
| `0x1F`, `0x29`, `0x33` | 2 | 2 | 4, 6, 8 | double, thick line inside |

**Read only.** The reader also accepts:

| Value | Read as |
|---|---|
| 2 | the same as 1 |
| 3 | 1 pt single, with a dashed line style |
| 4, 5 | the same as `0x16` |
| anything else | the 1 pt default |

**A writer should use only the values in the first table.** The program can be made to store others, but they are lost the next time the file is opened. The program's limit is 4 points: "The maximum border thickness for a box is 4 points."

### How the value is worked out

The program holds a border as a **pen code**: `1500 + outer width + 10 × inner width`. 1500 is no pen and 1501 a hairline.

| Pen | Stored value |
|---|---|
| none | 0 |
| hairline | `0x0A` |
| the default (width 2) | 1 |
| anything else | `10 + outer / 2 + 5 × inner`, with integer halves |

Odd widths round down, so pen code 1505 is stored as `0x0C`, the same as 1504.

The Boxes > Border Style menu's command ids are the pen codes themselves:

| Menu item | Pen code | Value | Menu item | Pen code | Value |
|---|---|---|---|---|---|
| 1 | 1500 | `0x00` | 7 | 1501 | `0x0A` |
| 2 | 1502 | `0x01` | 8 | 1504 | `0x0C` |
| 3 | 1506 | `0x0D` | 9 | 1508 | `0x0E` |
| 4 | 1542 | `0x1F` | 10 | 1524 | `0x16` |
| 5 | 1562 | `0x29` | 11 | 1526 | `0x17` |
| 6 | 1582 | `0x33` | 12 | 1528 | `0x18` |

The program applies any pen code from 1500 to 1599 when the command is sent to it directly, not only the twelve on the menu. Those outside the reader's table don't survive: pen code 1503 is stored as `0x0B` and 1599 as `0x3B`, and both read back as the 1 pt default.

### Samples

| Value | Sample | Value | Sample |
|---|---|---|---|
| `0x00` | NoBorder | `0x16` | DoubleBorder2 |
| `0x01` | SingleBorder1 | `0x17` | DoubleBorder4 |
| `0x0A` | HairlineBorder | `0x18` | DoubleBorder6 |
| `0x0C` | SingleBorder2 | `0x1F` | DoubleBorder1 |
| `0x0D` | SingleBorder3 | `0x29` | DoubleBorder3 |
| `0x0E` | SingleBorder4 | `0x33` | DoubleBorder5 |

## Box shape

| Value | Shape |
|---|---|
| 0, and any other value | rectangle |
| 1 | rounded rectangle |
| 2 | octagon: a rectangle with each corner cut off diagonally |

Shadows and double borders follow the shape. How shaped boxes are sized and drawn is in [box size](../../rendering/box-size.md#rounded-and-octagonal-boxes) and [drawing](../../rendering/drawing.md#shapes).

## Shadow summary

Offset 6 is a sum that describes the box's shadow:

| Part | Value |
|---|---|
| base | 1 when the [shadow type](0x0092-shadow.md#shadow-types) is 2–4, 2 for any other type |
| left edge | +10 |
| right edge | +20 |
| top edge | +40 |
| bottom edge | +80 |

It is 0 when there is no shadow. A right and bottom drop shadow is 2 + 20 + 80 = 102.

**Reading.** The reader treats the value as one of a fixed list of presets and sets the box's shadow from it. The `0x0092` that follows then replaces that shadow, so the summary only matters in a file with no `0x0092`. A value not in the list, such as the 3D Gold style's 152, leaves the box without a shadow until the `0x0092` is read.

| Summary | Type | Offsets (v, h) | Edges |
|---|---|---|---|
| 0 | 0 | 0, 0 | none |
| 1, 91 | 2 | 4, −4 | left, bottom |
| 2, 92 | 1 | 4, −4 | left, bottom |
| 41 | 3 | −4, 4 | top |
| 81 | 3 | 4, 4 | bottom |
| 101 | 2 | 4, 4 | right, bottom |
| 102 | 1 | 4, 4 | right, bottom |
| 111 | 4 | 4, 4 | left, right, bottom |

The layout takes a box's shadow from its `0x0092`, never from this field.

## Reading the line style

On a border, 1 and 2 are solid, 3 dotted and 4 dashed. 0 and anything else leave the border solid, because "no border" is border style 0.

## The chart frame

`0x0095` and [`0x0096`](0x0092-shadow.md) are the border and shadow of a frame the program can draw round the chart at the page margins ([drawing](../../rendering/drawing.md#the-chart-frame)). The border style is 0 in every sample but `Generated/Border/ChartFrame*`, which set it by editing the file.

The save writes the frame's shadow summary from its shadow, whatever the file held: 0 when the border style or the shadow type is 0, otherwise the base and the left, right and top edges, whatever the offsets: 71 for shadow types 2 to 4 and 72 for any other type. The 3D Gold style's 152 is saved as 72.

## Versions

| Feature | Microsoft's edition | Org Plus |
|---|---|---|
| box shape | no command; drawn when a file has it | `_PGSetShape` |
| chart frame | no command; drawn when a file has it | 🟡 supported |
| border styles 2–5 | read only | 🟡 written by older versions |

`Samples/Generated/Shape` sets the box shape by editing a chart before the program opens it.

## Evidence

- The border reader, with its border-style and shadow-summary tables, is at `0x496232`.
- The frame's summary on save: the program's saves of `Draw/Rectangle.opx` with the frame's border style 0 and 12, every shadow type from 0 to 9, offsets of −4 and 6 and a stored summary of 152 (`test_the_chart_frames_shadow_summary_is_written_from_its_shadow`), and of OrgPlus 4's `Acme Computers.opx`, which stores 152 and is saved with 72.
- `HH`: `Generated/Draw/Rectangle.opx`, drawn with the program's rectangle tool, holds 9 on its shape's border; opened and saved again it holds 0.
- The fill and outline painters that draw the shapes are at `0x43170A` and `0x42ECD2`.
- Sweeping offset 2 from 0 to 60 in the harness: the values in the tables draw differently, and every other value changes nothing, not even the saved file.
