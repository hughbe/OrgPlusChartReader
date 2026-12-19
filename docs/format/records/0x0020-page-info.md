# `0x0020` PageInfo

Chart-wide settings: the character set, the background colour, the gap between subtrees, a default number format and the widths of the title's side parts. The program calls it the "view info".

| | |
|---|---|
| Length | 34 |
| Found in | `0x4003`, after `0x0021` |
| Required | yes: "No view info was found." |
| C# | `BodyInfoRecord` |

## Layout

| Offset | Type | Field | |
|---|---|---|---|
| 0 | u16 | cb | 34 |
| 2 | u16 | box count | The boxes the program numbers: the `0x0050` records in the chart, and one for each [co-manager group](0x0041-group.md), whose silent position is numbered but never written ([numbering](0x0050-box-index.md#numbering)). Ignored on read. |
| 4 | char[4] | default currency symbol | The writer stores `"$"` and a NUL. The last two bytes are never written, so they hold leftover data. Ignored on read. |
| 8 | char | default decimal separator | Always `.`. Ignored on read. |
| 9 | char | default thousands separator | Always `,`. Ignored on read. |
| 10 | u16 | currency symbol before the amount | Always 1. Ignored on read. |
| 12 | u16 | default decimal digits | Always 2. Ignored on read. |
| 14 | u16 | **character set** | 1 = ANSI, 0 = the OEM code page ([strings](../conventions.md#strings)). The program always writes 1. |
| 16 | RBG4 | **background colour** | Flag byte 1 = the default. |
| 20 | u32 | **gap between subtrees** | View units; 22 in every sample. See [below](#the-gap-between-subtrees). |
| 24 | u32 | **title side width** | View units. The most the title's left and right parts take off the centre part. See [below](#the-title-side-widths). |
| 28 | u32 | **footer side width** | The same for the bottom row's parts. |
| 32 | u16 | background colour `HH` | `0x00FF` with the default white, otherwise 0. Ignored on read. |

The reader uses only offsets 14–31.

## The default number format

Offsets 4–13 have the same layout as the middle of a [`0x0071` NumberFormat](0x0071-number-format.md): symbol, separators, symbol position, digits. They are the chart's default number format, which Microsoft's edition fixes at `$`, `.`, `,`, symbol first, two digits.

## The gap between subtrees

The layout keeps neighbouring subtrees this far apart beyond what their [contours](../../rendering/contours.md) need, in every group, whatever the group's own spacing in [`0x0054` BoxLayout](0x0054-box-layout.md) ([groups](../../rendering/groups.md#the-order-of-the-layout)). Boxes side by side are still kept the group's gap between boxes apart. No menu or dialog changes it. When the program opens a chart from another edition it resets this field to 22 and each group's spacing together, and reports "Change the spacing between boxes".

## The title side widths

The title layout gives the title's left and right parts (0 and 2) offset 24 each, and the centre part (1) what is left between the margins ([the title](../../rendering/drawing.md#the-title)). Offset 28 does the same for the bottom row's parts 3, 4 and 5. A side takes no more than leaves room for the centre part's text and 10 more, but it may always take 72, so a wide value can narrow the centre title until it wraps. Both are 0 in the charts, which gives the centre part the whole width; the style file has 144 (one inch) for both. The program zeroes them when it opens a chart from another edition.

On screen the program draws a dotted guide line at each side width in from each margin.

## Reading

A character set other than 0 or 1 refuses the file: "MS Organization Chart does not support the character set used by this file."

## Versions

No difference is known between the builds. The junk in the last two bytes of offset 4 is 0 in the later build's charts and non-zero in `3DGOLD.OPS` and `TEMPLATE.MSO`.

## Evidence

- Offset 2 is the number of `0x0050` records plus the number of co-manager groups in all 796 samples, 687 of them written by the 1995 build; `Generated/Structure/CoManagers` holds three boxes and says 4.
- The title side widths: `0x48D237` reads offsets 24 and 28 through `0x495134` into the document's `+0xA6` and `+0xAA`, which the title layout (`0x4D3558`) and the screen's guides (`0x4AA598`) use. With offset 24 set to 300, 500 and 1000, `Lots.opx`'s title stays on one line, wraps to two and to one word a line, and the chart starts at 41, 74 and 734 (`Harness/tests/test_findings.py`).
- The gap between subtrees: the taint trace (`orgharness.probes.ReadTrace`) shows offsets 14 to 19 read by `0x48D237`, which keeps offset 20, in the chart's units (`0x495134`), in the document at `+0x1D2` (`0x48D320`). The layout's top (`0x4375BE`, called at `0x4953BE`) puts it in `0x5310D0`, which the row routine adds to each clearance (`0x42455A`). With offset 20 set to 22, 40 and 100, a tree of two groups of two boxes under a root puts the two groups' nearest boxes 206, 224 and 284 apart.
