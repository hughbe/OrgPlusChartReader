# `0x0021` ViewUnits

Sets the unit of every coordinate and distance in the file. The program calls it VIEWUNITS.

| | |
|---|---|
| Length | 8 |
| Found in | `0x4003`, first |
| Required | yes, before `0x0020`, `0x0022` and `0x0091`: "No valid VIEWUNITS found." |
| C# | `ViewUnitsRecord` |

## Layout

| Offset | Type | Field | Value |
|---|---|---|---|
| 0 | u16 | cb | 8 |
| 2 | u16 | unused | 0. Never read: no value changes the drawing or the saved file. |
| 4 | u16 | base units per inch | 144 |
| 6 | u16 | percentage scale | 100 |

Units per inch = offset 4 × offset 6 ÷ 100.

The program always writes `{8, 0, 144, 100}`, so a view unit is 1/144 inch. When it reads a measurement it converts it: `value × 144 / VIEWUNITS` ([units](../conventions.md#units)).

## Reading

A result of 0 refuses the file: "No valid VIEWUNITS found."

## Versions

Every file seen, from every writer, has 144 and 100.
