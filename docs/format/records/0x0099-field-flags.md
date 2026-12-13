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

Org Plus's "Exclude Amounts" dialog has two lists of boxes, **Include in Computations** and **Exclude from Computations**, with buttons to move boxes between them (Exclude All, Exclude, Include, Include All). A box in the second list has the bit cleared on its fields. Below them an **Exclude from counts** check box sets [`0x009A`](0x009a-exclude-from-calculations.md). The dialog's template, `IDD_EXCLAMOUNTS`, doesn't survive in the 1995 build.

## Evidence

- The dialog is resource `IDD_EXCLAMOUNTS` of Org Plus for Windows 3.0's `OPW.EXE` (`orgharness.orgplus3.dialog`): static texts "I&nclude in Computations:" and "E&xclude from Computations:" over list boxes 1002 and 1007, buttons 1003–1006, and check box 1001, "Exclude from &counts". `test_org_plus_3_exclude_amounts_dialog_has_two_lists`.
- Bit `0x02` is the program's field property `0x6C` ([the property interface](../../reverse-engineering/program.md#the-property-interface)).
