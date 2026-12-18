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

When enabled, the pagination prints the chart smaller so that it fits pages-across × pages-down pages, and keeps the scale it arrived at in offset 4 ([fitting to pages](../../rendering/page.md#fitting-to-pages)). The scale is never more than 1: a chart that already fits is printed at its own size, with the scale 0.

Every sample has `0a 00 00 00 00 00 01 00 01 00`: off, one page by one page.

## Reading

`0x48C9D2` reads it: offset 2 sets flag 4 of the document's `+0x2A`, offset 4 goes to `+0x1F2`, offset 6 to `+0x3A` and offset 8 to `+0x26E`.

[Converting](../versions.md#opening-a-chart-from-another-edition) a chart from another edition turns fitting off, after the open has fitted it. The chart keeps the scale and the enlarged margins it was fitted with, and is printed at its own size between them.

## Evidence

- The conversion (`0x49A311`) sets `+0x2A` to 3, which clears flag 4. `Edition/FitToPages` (`MarginsTwoPages` fitted to one page, marked as another edition's) is saved with offset 2 at 0, the scale 813 and margins of 244, 123, 89 and 89 (`test_another_editions_fitted_chart_keeps_the_margins_and_scale_it_was_fitted_with`).
- `Generated/Layout/MarginsTwoPages` (a row 1943 wide between margins of 200 and 100, two pages) fitted to one page by one puts its stem at 812 instead of 1274; with a stored scale of 500 or 750 at 674 or 739, since the margins are taken at the stored scale first. Fitted to one page by two it is at 812, to two by one at 1274. `Harness/tests/test_findings.py` reruns these, and `PaintedTests` compares the whole drawing for these and 35 more variants of five charts.
