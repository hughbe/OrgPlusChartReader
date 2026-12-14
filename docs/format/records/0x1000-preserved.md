# `0x1000`–`0x13E7` Preserved records

Objects that Org Plus writes into the file as they stand in memory. Object *n* (0–999) of class `0x6F` becomes record `0x1000 + n`. The only one Org Plus for Windows 3.0 makes is object 0, the **calculation order** of the chart's formulas: record `0x1000`.

| | |
|---|---|
| Length | variable; 1864 for `0x1000` |
| Found in | `0x4003`, after the drawing shapes |
| C# | `CalculationOrderRecord` for `0x1000`; `OrganizationChartRecord` for the rest |

## Layout of `0x1000`

| Offset | Type | Field |
|---|---|---|
| 0 | u16 | a memory handle: meaningless in a file |
| 2 | u16[30] | the order: field numbers, in the order their formulas are worked out; `0xFFFF` ends it |
| 62 | u16[30][30] | the dependants: row *f* lists the calculated fields whose formulas depend on field *f*, directly or through other formulas; `0xFFFF` ends a row |
| 1862 | u16 | 1 when there is no order, 0 when there is |

## What the fields mean

A chart has up to 30 fields, so 30 slots and 30 rows. A field whose [formula](0x0013-formula.md) uses another calculated field must be worked out after it; the order is the fields with formulas, sorted so. Formulas with the Count function don't depend on their field's values, so they add no dependency.

"No order" (offset 1862 = 1, every slot `0xFFFF`) means the order must be worked out again before the chart is recalculated. That is its state when no field has a formula, as in both of Org Plus for Windows 3.0's style files, and after a circular reference among formulas, when Org Plus says: "OPW has detected a circular reference among formulas that originated in your OPX file. OPW will not attempt to recompute the chart until the circular reference is corrected."

Offset 0 is whatever handle the object had when it was saved, so it differs between files with the same order (20702 and 21534 in the two style files).

## Reading

A reader can ignore the record: the order follows from the formulas, and Org Plus works it out again whenever a formula changes. The other ids, `0x1001`–`0x13E7`, have never been seen; keep them as they are.

## Versions

| | Org Plus for Windows 3.0 | Microsoft's edition |
|---|---|---|
| makes class `0x6F` objects | object 0, the calculation order; others, numbered from 1000, while the Find dialog is open, which aren't saved | never |
| reads the records | yes, into the store as they are | no: skipped like any unknown id |
| writes them | yes, for ids 0–999 | has the code, but never has an object to write |

So **a `0x1000` record is lost** when Microsoft's edition opens a file and saves it, which does no harm, since it has no formulas.

❓ Whether another Org Plus edition makes objects 1–999.

## Evidence

In Org Plus for Windows 3.0's `OPW.EXE` (addresses are segment:offset; [the program](../../reverse-engineering/program.md#org-plus-for-windows-30)):

- The writer `9:5E92` counts the class `0x6F` objects (`10:AE98`), takes each one's id (`10:AFAA`), skips ids of 1000 (`0x3E8`) or more, gets the object (`10:6C36`) and writes its contents, the block from offset 16 for its size less 16, as record `0x1000 + id` (`9:5F8F`). The reader (`12:1108`, `cmp 0x1000` at `12:1574`) puts each such record back as the object of that id (`12:0FC2`).
- Object 0 is made by `24:0974` with size `0x748` (1864) and is locked and unlocked through `24:0974`/`24:0A52`, which store its memory handle at offset 0. `24:0A78` resets it: every slot and row entry `0xFFFF` and offset 1862 = 1. `24:0B88` sets a slot and clears offset 1862; `24:0C04` reads a slot; `24:0C7A` reads offset 1862; `24:0CE0` adds a field to a row; `24:0D98` tests whether a field is in a row; `24:0E40` reads a row entry.
- `25:A8C2` works out the order (called by `24:641A`); on a circular reference `25:AB50` resets the object and shows string 9041. The recalculation `24:644E` does nothing while offset 1862 is set, and otherwise works out each field in the order (`24:6DFE`, `24:6F98`).
- Ids from 1000 are the Find dialog's (`0x44C`, `0x456`, `0x457`, made in segment 25 through `23:657C` and `23:65F4`).
- `Samples/OPS/3DGOLD.OPS` and `3DGRAY.OPS` each have a 1864-byte `0x1000`: a `u16` (20702, 21534), 1860 bytes `FF`, `u16` 1. None of the four OPX samples from the same disc has one. `Ctor_OrgPlus3Samples_AreOrgPlusForWindowsFiles`, `Create_CalculationOrder_ReadsTheOrderAndEachFieldsDependants`.
