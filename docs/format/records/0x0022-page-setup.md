# `0x0022` PageSetup

The page: margins, where the chart sits on it, and the printer.

| | |
|---|---|
| Length | 45 or more |
| Found in | `0x4003` |
| C# | `PageSetupRecord` |

## Layout

Measurements are in view units.

| Offset | Type | Field | |
|---|---|---|---|
| 0 | u16 | cb of the fixed part | 44 |
| 2 | u16 | layout direction | Must be 0, top to bottom. |
| 4 | u16 | orientation | 0 portrait, 1 landscape, from the printer's `dmOrientation`. It doesn't change the layout. |
| 6 | u16 | unused | 0. Never read. |
| 8 | u16 | **centre vertically** | When set, the chart is centred down its pages and offset 40 is ignored. |
| 10 | u16 | **centre horizontally** | When set, the chart is centred across its pages and offset 36 is ignored. |
| 12 | u32[4] | **page margins** | left, right, top, bottom |
| 28 | u32 | printer edge allowance | 14 when the printer reports an unprintable strip on both axes, otherwise 0. The page-break drawing adds it to the margins. It doesn't move the chart. |
| 32 | u16 | paper size | The printer's `dmPaperSize` (1 = Letter). It doesn't change the layout. |
| 34 | u16 | use the default printer | 1: the chart prints to the default Windows printer, and the reader drops a saved printer name that differs from it. 0: the chart keeps its own printer. |
| 36 | u32 | **chart anchor x** | The x of the chart's stem on the page. Used when offset 10 is clear. |
| 40 | u32 | **chart anchor y** | The top of the chart, measured from the top of the page. Used when offset 8 is clear. |
| 44 | string | printer | `device,driver,port`, such as `HP LaserJet 4/4M Plus PS 600,adobeps,LPT2:`. Often empty: a single NUL. When offset 34 is 1, the program saves the default printer: the `device=` line of the `[windows]` section of `WIN.INI`, as it is when the chart is saved. |

How the margins, centring flags and anchor place the chart is in [The page](../../rendering/page.md).

## Values seen

| Field | Samples |
|---|---|
| centre vertically | 0 |
| centre horizontally | 1 |
| margins | 0, 72, or 37/37/27/27 (`TEMPLATE.MSO`) |
| edge allowance | 0, 7, 14 |
| use the default printer | 1 |
| anchor x | 611–639. New charts start at 90. |
| anchor y | 41 and 139. New charts start at 18. |

The program saves the anchor x it ended up with, centred or not, which is why a shadow on the left or right of the boxes moves the stored value by 2.

## Reading

- A layout direction other than 0 refuses the file: "MS Organization Chart can only import charts that are formatted from top to bottom."
- The printer string is compared with the current Windows printer.
- The orientation and paper size are stored but make no difference to the layout: the program lays the chart out on the page its printer gives it.

## Versions

When the program opens a chart from another edition it clears offset 8 and sets offset 10.

🟡 Layout directions other than top to bottom belong to Org Plus.

## Evidence

- The pagination routine at `0x4D23C0` reads the two centring flags (document flags `0x00040000` and `0x00020000`).
- A new chart and the [`0x0089`](0x0089-dev-mode.md) reader both set the edge allowance from what the printer reports.
- `orgharness.stubtrace` follows the harness's answers to the saved file. The printer string at offset 44 comes from `GetProfileStringA` called in `0x4E14D9`. The harness has no `WIN.INI`, so its samples save an empty string. With `device=HP LaserJet 4,HPPCL5E,LPT1:` in `WIN.INI`, the program saved `HP LaserJet 4,HPPCL5E,LPT1:` (`test_the_saved_printer_is_the_default_printer_in_win_ini`).
- The anchor x at offset 36 is computed from `GetTextExtentPointA` (called in `0x4E7BE0`) and `GetTextMetricsA` (`0x4E794D`): it depends on the widths of the chart's text, so it is only as faithful as the harness's text measurement.
