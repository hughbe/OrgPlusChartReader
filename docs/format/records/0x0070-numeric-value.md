# `0x0070` NumericValue

The numeric value of an amount field in one box. An Org Plus feature.

| | |
|---|---|
| Length | 8 |
| Found in | `0x4008` (box text) |
| Status | program only; ignored on read |
| C# | `NumericValueRecord` |

## Layout

A little-endian IEEE 754 double: the field's value.

It is written only when the field's text parses as a number, which is when [`0x0099`](0x0099-field-flags.md) bit 0 is clear.

## Versions

Only a file from Org Plus can have one. Microsoft's edition turns every amount field into a text field when it opens a file, so it never reads this record and never has an amount field to write one for. See [field definitions](0x0010-0x0012-field-definitions.md).
