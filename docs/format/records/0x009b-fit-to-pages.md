# `0x009B` FitToPages

The "fit to pages" print setting.

| | |
|---|---|
| Length | 10 |
| Found in | `0x4003` |
| C# | `FitToPagesRecord` |

## Layout

| Offset | Type | Field |
|---|---|---|
| 0 | u16 | cb = 10 |
| 2 | u16 | enabled |
| 4 | u16 | scale, in thousandths; 0 = none |
| 6 | u16 | pages across |
| 8 | u16 | pages down |

When enabled, the print layout makes the chart cover pages-across × pages-down pages, allowing for overlaps, and writes the scale it arrived at back to offset 4.

Every sample has `0a 00 00 00 00 00 01 00 01 00`: off, one page by one page.
