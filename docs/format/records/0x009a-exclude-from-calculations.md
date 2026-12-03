# `0x009A` ExcludeFromCalculations

Marks a box whose amounts are left out of every calculation. An Org Plus feature.

| | |
|---|---|
| Length | 4 |
| Found in | `0x4007`, after the box's `0x0051` |
| Status | program only |
| C# | `ExcludeFromCalculationsRecord` |

## Layout

| Offset | Type | Field |
|---|---|---|
| 0 | u16 | cb = 4 |
| 2 | u16 | 1 |

## Reading

The reader sets the box's "excluded" flag from the `u16` at offset 2. [`0x0051`](0x0051-box.md) offset 18 sets the same flag.

## What the flag does

A [formula](0x0013-formula.md) skips an excluded box, and a hidden one, so neither counts towards `@sum`, `@avg` and the other functions.

The only thing in the interface that sets the flag is the OK button of Org Plus's "exclude amounts" dialog. That dialog also sets, for each field of the box, whether the field counts ([`0x0099`](0x0099-field-flags.md) bit 1): on for every field in its first list and off for every field in its second.

## Versions

Microsoft's edition reads and writes the record but has no formulas for it to affect, and no way to set it.

## Evidence

- The flag is box flag `0x200`. It backs the program's box property `0x6D`, which reads as 1 ("included") when the flag is clear; the setter sets the flag when the property is 0.
- The formula accumulator at `0x502CA8` skips a box whose property `0x6D` is 0 or whose box flag `0x04` (hidden) is set.
