# `0x0071` NumberFormat

How an amount field's number is shown: currency symbol, separators and digits. An Org Plus feature.

| | |
|---|---|
| Length | 18 |
| Found in | `0x4008`, in both field definitions and box text |
| Status | program only; ignored on read |
| C# | `NumberFormatRecord` |

## Layout

| Offset | Type | Field |
|---|---|---|
| 0 | u16 | cb = 18 |
| 2 | u16 | the "show the field's label" flag, as [text-style](0x0061-text-style.md) property `0x05` |
| 4 | char[4] | currency symbol, for a currency format; otherwise empty. The bytes after its terminating zero are whatever the program's buffer held: read up to the zero. |
| 8 | char | decimal separator |
| 9 | char | thousands separator |
| 10 | u16 | 1 when the currency symbol goes before the amount |
| 12 | u16 | decimal digits |
| 14 | u16 | a value derived from the text's alignment |
| 16 | u16 | flags: bit 0 = currency, bit 4 = an explicit digit count |

[`0x0020` PageInfo](0x0020-page-info.md) offsets 4–13 hold the chart's default in the same layout as offsets 4–13 here.

## Where the values come from

The separators and symbol come from Windows's `[Intl]` settings at the moment the field is saved:

| Field | Windows setting |
|---|---|
| currency symbol | `sCurrency` |
| decimal separator | `sDecimal` |
| thousands separator | `sThousand` |
| symbol before the amount | `iCurrency` is 0 or 2 |
| decimal digits | the format's own value when it has flag `0x10`; otherwise `iCurrDigits` for currency, or `iDigits` |

The program's number formatting also reads settings from `OrgPlus.ini`, section `[AMOUNTEDIT]`: `DigsPrePosExp`, `UseNegExp`, `OverrideDecDigs` and others.

## The field extras

One routine writes the four records that describe an amount field, with two switches, so which appear depends on where the field is:

| Record | In a field definition | In box text |
|---|---|---|
| `0x0071` NumberFormat | always | always |
| [`0x0013`](0x0013-formula.md) Formula | when the field has a formula | – |
| [`0x0099`](0x0099-field-flags.md) FieldFlags | – | always |
| [`0x0070`](0x0070-numeric-value.md) NumericValue | – | when the text is a valid number |

A new amount field in a box copies the field definition's number format.

## Versions

Only a file from Org Plus can have one. Microsoft's edition never reads it. The help file's name for these fields is "Amount Fields".

## Evidence

Org Plus for Windows 3.0, run by the harness (`orgharness.opw`), with Windows 3.1's US `[intl]` settings: two amount fields made through Edit > Define Labels... on `SAMPLE3.OPX` are saved with `0x0071` = `12 00 00 00 | 00 ?? ?? ?? | 2E 2C | 01 00 | 02 00 | 47 08 | 0A 00`. The currency symbol is empty, and the three bytes after it change from one record to the next ("Box", "d L", "Rai": text left in the buffer). The separators are `sDecimal` and `sThousand`, the symbol goes first (`iCurrency` 0), and the digit count is `iDigits` (2). A computed value is shown with them, without a leading zero (`iLzero` 0): "1,000.00", ".00". `test_org_plus_3_works_out_formulas_by_scope`.
