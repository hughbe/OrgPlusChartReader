# `0x1000`–`0x13E7`, `0x2000`–`0x23E7` Preserved records

Objects that Org Plus writes into the file as they stand in memory. Object *n* (0–999) of class `0x6F` becomes record `0x1000 + n`, or `0x2000 + n` from OrgPlus 4. The only one that reaches a file is object 0, the **calculation order** of the chart's formulas.

| | |
|---|---|
| Length | variable; object 0 is 1864 bytes from Org Plus for Windows 3.0 and 3728 from OrgPlus 4 |
| Found in | `0x4003`, after the drawing shapes |
| C# | `CalculationOrderRecord` for object 0 (ids `CalculationOrder` and `CalculationOrder32`); `OrganizationChartRecord` for the rest |

## Layout of object 0

932 integers: `u16` from Org Plus for Windows 3.0 (`0x1000`), `u32` from OrgPlus 4 (`0x2000`). "Unused" is all ones, `0xFFFF` or `0xFFFFFFFF`.

| Index | Offset (`u16`) | Field |
|---|---|---|
| 0 | 0 | a memory handle: meaningless in a file |
| 1–30 | 2 | the order: field numbers, in the order their formulas are worked out; unused ends it |
| 31–930 | 62 | the dependants: row *f* (30 values) lists the calculated fields whose formulas depend on field *f*, directly or through other formulas, in calculation order; unused ends a row |
| 931 | 1862 | 1 when there is no order, 0 when there is |

## What the fields mean

A chart has up to 30 fields, so 30 slots and 30 rows. A field whose [formula](0x0013-formula.md) uses another calculated field must be worked out after it; the order is the fields with formulas, sorted so. Formulas with the Count function don't depend on their field's values, so they add no dependency. When one field changes, OrgPlus 4 recalculates only that field's row; otherwise it works through the whole order.

"No order" (index 931 = 1, every slot unused) means the order must be worked out again before the chart is recalculated. That is its state when no field has a formula, as in both of Org Plus for Windows 3.0's style files and every chart and style OrgPlus 4 saves, and after a circular reference among formulas, when Org Plus says: "OPW has detected a circular reference among formulas that originated in your OPX file. OPW will not attempt to recompute the chart until the circular reference is corrected."

The handle is whatever the object had when it was saved, so it differs between files with the same order (20702 and 21534 in the two style files).

## Reading

A reader can ignore these records: the order follows from the formulas, and Org Plus works it out again whenever a formula changes. The other ids, `0x1001`–`0x13E7` and `0x2001`–`0x23E7`, have never been seen; keep them as they are. OrgPlus 4 reads only `0x2000`–`0x23E7`, so it drops an older program's `0x1000` records.

## Versions

| | Org Plus for Windows 3.0 | OrgPlus 4 | Microsoft's edition |
|---|---|---|---|
| ids | `0x1000`–`0x13E7` | `0x2000`–`0x23E7` | `0x1000`–`0x13E7` |
| object 0's values | 16-bit | 32-bit | |
| makes class `0x6F` objects | object 0; others, numbered from 1000, while the Find dialog is open, which aren't saved | object 0 in every chart; dialog state from 1100, which isn't saved | never |
| reads the records | yes, into the store as they are | `0x2000`–`0x23E7` only | no: skipped like any unknown id |
| writes them | yes, for ids 0–999 | yes, for ids 0–999 | has the code, but never has an object to write |

So **a `0x1000` record is lost** when Microsoft's edition opens a file and saves it, which does no harm, since it has no formulas.

❓ Whether another Org Plus edition makes objects 1–999.

## Evidence

In Org Plus for Windows 3.0's `OPW.EXE` (addresses are segment:offset; [the program](../../reverse-engineering/program.md#org-plus-for-windows-30)):

- The writer `9:5E92` counts the class `0x6F` objects (`10:AE98`), takes each one's id (`10:AFAA`), skips ids of 1000 (`0x3E8`) or more, gets the object (`10:6C36`) and writes its contents, the block from offset 16 for its size less 16, as record `0x1000 + id` (`9:5F8F`). The reader (`12:1108`, `cmp 0x1000` at `12:1574`) puts each such record back as the object of that id (`12:0FC2`).
- Object 0 is made by `24:0974` with size `0x748` (1864) and is locked and unlocked through `24:0974`/`24:0A52`, which store its memory handle at offset 0. `24:0A78` resets it: every slot and row entry `0xFFFF` and offset 1862 = 1. `24:0B88` sets a slot and clears offset 1862; `24:0C04` reads a slot; `24:0C7A` reads offset 1862; `24:0CE0` adds a field to a row; `24:0D98` tests whether a field is in a row; `24:0E40` reads a row entry.
- `25:A8C2` works out the order (called by `24:641A`); on a circular reference `25:AB50` resets the object and shows string 9041. The recalculation `24:644E` does nothing while offset 1862 is set, and otherwise works out each field in the order (`24:6DFE`, `24:6F98`).
- Ids from 1000 are the Find dialog's (`0x44C`, `0x456`, `0x457`, made in segment 25 through `23:657C` and `23:65F4`).
- `Samples/OPS/3DGOLD.OPS` and `3DGRAY.OPS` each have a 1864-byte `0x1000`: a `u16` (20702, 21534), 1860 bytes `FF`, `u16` 1. None of the four OPX samples from the same disc has one. `Ctor_OrgPlus3Samples_AreOrgPlusForWindowsFiles`, `Create_CalculationOrder_ReadsTheOrderAndEachFieldsDependants`.

The 1995 build writes them at `0x469CDD`, with the same header and the same tests. Its reader has no test against `0x13E7` or `0x13E8`.

In OrgPlus 4's `Opw32.exe`:

- It writes object *n* of class `0x6F` as record `0x2000 + n`, with the object's data from offset `0x10` (`0x47AE9F`). Its reader (`0x4A184E`) accepts only ids `0x2000`–`0x23E7`.
- Object 0 (from the Amounts source `AMTAPI.C`): `0x401866` gets object 0 of the document, or creates it at `0xE90` bytes, and stores its handle in the first value (`0x4018EA`). `0x40190E` empties it: the flag 1 and every other value −1. `0x4019E8` sets a place in the order and clears the flag; `0x401AB5` adds to a field's row of dependants. `0x4064D0` (`AMTS.C`) builds the order, and on a cycle `0x4067C4` empties it and shows string 9041. `0x406A45` recalculates: nothing when the flag is set (`0x406AC3`), else the whole order (`0x4073B0`) or, when one field changed, that field's row (`0x40745C`).
- Its other class-`0x6F` objects, ids 1100, 1101, 1110 and 1111, hold dialog state (sorting, copying, finding: `0x53045B`, `0x45365F`, `0x493B7A`, `0x4977A3`); the writer stops before them (`0x47AF12`).
- All 46 charts and styles of OrgPlus 4 have record `0x2000`, 3728 bytes, with every value −1 and the flag 1, and none has an id from `0x1000`: `OrgPlus4_Charts_AreTheClassicFormat`, `test_orgplus4_preserved_objects_are_32_bit`, `PreservedObject_32BitRange_IsPreserved`, `CalculationOrder32_ReadsTheOrderAndTheDependants`.
