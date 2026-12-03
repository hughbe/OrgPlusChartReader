# `0x0090` ColorPalette

The chart's colour palette: the colours the Color dialog offers.

| | |
|---|---|
| Length | 4 + 4*n* |
| Found in | `0x4003`, after `0x0021` |
| Status | program only |
| C# | `ColorPaletteRecord` |

## Layout

| Offset | Type | Field |
|---|---|---|
| 0 | u16 | cb = 4 + 4*n* |
| 2 | u16 | *n*, the number of entries (at most 255) |
| 4 | RBG4[*n*] | the colours |

An entry that is still one of the program's 16 standard colours is written from its built-in table, with the flag byte set to 1.

## What it does

The entries replace the Color dialog's swatches in order. Entry 0 is the top-left swatch, and entry 8 the first of the second row. A chart whose entry 0 is `12 34 56` gets that colour when the top-left swatch is picked.

## When it is written

Only when the chart was read with one. A chart without a palette is saved without it, and the dialog shows the standard colours.

## Evidence

`Samples/Generated/Palette` adds a palette by edit, picks its first entry for the box fill, and has the program save it.
