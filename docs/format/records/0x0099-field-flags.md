# `0x0099` FieldFlags

The flags of an amount field in one box. An Org Plus feature.

| | |
|---|---|
| Length | 4 |
| Found in | `0x4008` (box text) |
| Status | program only; ignored on read |
| C# | `FieldFlagsRecord` |

## Layout

| Offset | Type | Field |
|---|---|---|
| 0 | u16 | cb = 4 |
| 2 | u16 | the field's flag word |

| Bit | Meaning |
|---|---|
| `0x01` | the text isn't a valid number |
| `0x02` | the field's amount **counts in calculations** |
| `0x20` | the field has a formula |

A new amount field starts with bits `0x01` and `0x02` set.

## Counting in calculations

A [formula](0x0013-formula.md) adds a box's field only when bit `0x02` is set, the box isn't excluded ([`0x009A`](0x009a-exclude-from-calculations.md)) and the box isn't hidden.

The bit is cleared, box by box and field by field, by Org Plus's "exclude amounts" dialog. It is also cleared on every amount field of a box whose [`0x0051`](0x0051-box.md) offset 14 is set.

## Versions

Only a file from Org Plus can have one. Microsoft's edition never reads it.

❓ The labels of the two lists in the exclude-amounts dialog. Its template, `IDD_EXCLAMOUNTS`, doesn't survive in the 1995 build.

## Evidence

Bit `0x02` is the program's field property `0x6C` ([the property interface](../../reverse-engineering/program.md#the-property-interface)).
