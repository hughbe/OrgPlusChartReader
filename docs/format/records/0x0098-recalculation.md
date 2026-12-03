# `0x0098` Recalculation

Whether formulas are recalculated automatically. An Org Plus setting that Microsoft's edition always turns off.

| | |
|---|---|
| Length | 4 |
| Found in | `0x4003` |
| C# | `RecalculationRecord` |

## Layout

| Offset | Type | Field |
|---|---|---|
| 0 | u16 | cb = 4 |
| 2 | u16 | 1 = manual; 0 = automatic recalculation |

Every sample has 1.

## What it does

With automatic recalculation on, the program recalculates every [formula](0x0013-formula.md) after several kinds of edit, editing a box's text among them.

## Versions

| | Org Plus | Microsoft's edition |
|---|---|---|
| value | 0 or 1 | always saves 1 |

Microsoft's edition reads a 0 correctly, then turns the setting off again before it can act on it, and nothing in its interface turns it back on. So a file from Org Plus with 0 loses the setting when Microsoft's edition saves it.

## Evidence

The value is 1 unless document flag `0x08000000` is set. The only thing that sets the flag is reading this record with 0. The open routine then clears the flag before its own "recalculate on open" check, so that check can never fire. The recalculation routine is at `0x50763A`.
