# `0x0020` PageInfo

Chart-wide settings: the character set, the background colour, the gap between subtrees, a default number format and two guide positions. The program calls it the "view info".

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
| 2 | u16 | box count | The boxes the program numbers: the `0x0050` records in the chart, and one for each [co-manager group](0x0041-group.md), whose silent position is numbered but never written. Ignored on read. |
| 4 | char[4] | default currency symbol | The writer stores `"$"` and a NUL. The last two bytes are never written, so they hold leftover data. Ignored on read. |
| 8 | char | default decimal separator | Always `.`. Ignored on read. |
| 9 | char | default thousands separator | Always `,`. Ignored on read. |
| 10 | u16 | currency symbol before the amount | Always 1. Ignored on read. |
| 12 | u16 | default decimal digits | Always 2. Ignored on read. |
| 14 | u16 | **character set** | 1 = ANSI, 0 = the OEM code page ([strings](../conventions.md#strings)). The program always writes 1. |
| 16 | RBG4 | **background colour** | Flag byte 1 = the default. |
| 20 | u32 | **gap between subtrees** | View units; 22 in every sample. See [below](#the-gap-between-subtrees). |
| 24 | u32 | **guide inset 1** | View units. A draggable guide's position, measured in from the page margins. |
| 28 | u32 | **guide inset 2** | A second guide. |
| 32 | u16 | background colour `HH` | `0x00FF` with the default white, otherwise 0. Ignored on read. |

The reader uses only offsets 14–31.

## The default number format

Offsets 4–13 have the same layout as the middle of a [`0x0071` NumberFormat](0x0071-number-format.md): symbol, separators, symbol position, digits. They are the chart's default number format, which Microsoft's edition fixes at `$`, `.`, `,`, symbol first, two digits.

## The gap between subtrees

The layout keeps neighbouring subtrees this far apart beyond what their [contours](../../rendering/contours.md) need, in every group, whatever the group's own spacing in [`0x0054` BoxLayout](0x0054-box-layout.md) ([groups](../../rendering/groups.md#the-order-of-the-layout)). Boxes side by side are still kept the group's gap between boxes apart. No menu or dialog changes it. When the program opens a chart from another edition it resets this field to 22 and each group's spacing together, and reports "Change the spacing between boxes".

## The guides

The paint routine draws guide lines at the margin plus the inset on each side. Both are 0 in the charts; the style file has 144 (one inch) for both. The program zeroes them when it opens a chart from another edition.

## Reading

A character set other than 0 or 1 refuses the file: "MS Organization Chart does not support the character set used by this file."

## Versions

No difference is known between the builds. The junk in the last two bytes of offset 4 is 0 in the later build's charts and non-zero in `3DGOLD.OPS` and `TEMPLATE.MSO`.

## Evidence

- Offset 2 is the number of `0x0050` records plus the number of co-manager groups in all 796 samples, 687 of them written by the 1995 build; `Generated/Structure/CoManagers` holds three boxes and says 4.
- The gap between subtrees: the taint trace (`orgharness.probes.ReadTrace`) shows offsets 14 to 19 read by `0x48D237`, which keeps offset 20, in the chart's units (`0x495134`), in the document at `+0x1D2` (`0x48D320`). The layout's top (`0x4375BE`, called at `0x4953BE`) puts it in `0x5310D0`, which the row routine adds to each clearance (`0x42455A`). With offset 20 set to 22, 40 and 100, a tree of two groups of two boxes under a root puts the two groups' nearest boxes 206, 224 and 284 apart.
