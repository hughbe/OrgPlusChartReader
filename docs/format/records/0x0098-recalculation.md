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

Every sample from Microsoft's editions has 1. Org Plus for Windows 3.0's two style files have 0, as it saves by default; its four OPX samples have no `0x0098` at all.

## What it does

With automatic recalculation on, the program recalculates every [formula](0x0013-formula.md) after several kinds of edit, editing a box's text among them. Org Plus for Windows 3.0 also works out every formula when it opens a chart, and its Chart menu has Recalculate Amounts and Auto Recalculation.

## Versions

| | Org Plus | Microsoft's edition |
|---|---|---|
| value | 0 or 1; Org Plus for Windows 3.0 saves 0 for a chart that had no `0x0098` | always saves 1 |

Microsoft's edition reads a 0 correctly, then turns the setting off again before it can act on it, and nothing in its interface turns it back on. So a file from Org Plus with 0 loses the setting when Microsoft's edition saves it.

## Evidence

The value is 1 unless document flag `0x08000000` is set. The only thing that sets the flag is reading this record with 0. The open routine then clears the flag before its own "recalculate on open" check, so that check can never fire. The recalculation routine is at `0x50763A`.

Org Plus for Windows 3.0, run by the harness (`orgharness.opw`): opening each of its four OPX samples and saving it writes `0x0098` with 0, as in `3DGOLD.OPS` and `3DGRAY.OPS`. Setting `SuppressAutoRecalc=1` in `OrgPlus.ini`, section `[BBQA]` (Banner Blue's QA settings, read at `25:AD03`), doesn't change it. A chart whose amount field has a formula comes back from opening with every computed value worked out. `test_org_plus_3_opens_and_saves_its_samples_as_its_style_files_are`, `test_org_plus_3_works_out_formulas_by_scope`.
