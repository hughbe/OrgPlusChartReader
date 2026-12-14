# `0x1000`–`0x13E7`, `0x2000`–`0x23E7` Preserved records

Objects Org Plus keeps in a chart and writes back unchanged. The only one that reaches a file is object 0: the order in which OrgPlus 4's Amounts feature calculates its formula fields.

| | |
|---|---|
| Length | variable; object 0 is 1864 bytes from Org Plus for Windows 3.0 and 3728 from OrgPlus 4 |
| Found in | `0x4003`, after the drawing shapes |
| C# | `FormulaOrderRecord` for object 0 (ids `FormulaOrder` and `FormulaOrder32`); `OrganizationChartRecord` for the rest |

## Layout

After the drawing shapes, the writer saves the contents of every object of class `0x6F` as it stands. Object number *n* (0–999) becomes record `0x1000 + n`, or `0x2000 + n` from OrgPlus 4. Objects from 1000 are a program's own scratch storage and are never saved.

Object 0, the **formula order**, is an array of integers: 16-bit from Org Plus for Windows 3.0, 32-bit from OrgPlus 4.

| Index | Field | |
|---|---|---|
| 0 | handle | the object's handle in memory when it was saved. It means nothing in a file, so it differs from file to file. |
| 1–30 | **calculation order** | field numbers whose formulas are calculated in this order; −1 for an unused place. 30 is the program's limit of fields. |
| 31–930 | **dependents** | 30 lists of 30, one for each field: the formula fields that depend on it, directly or through other formulas, in calculation order. −1 ends a list. |
| 931 | **empty** | 1 when there is no order, so nothing is calculated; 0 when there is one |

## What the values mean

OrgPlus 4 builds the order when it opens a chart: it sorts the formula fields so that each comes after the field its formula uses, then lists, for each amount field without a formula, every formula that uses it. A chart whose formulas refer to each other in a circle gets an empty order, and a message. When one field changes, the program recalculates only that field's list; otherwise it recalculates the whole order. With the empty flag set it calculates nothing.

Every chart and style OrgPlus 4 saves has one. No sample has a formula field, so in all of them every value is −1 and the flag is 1.

The 16-bit object is the same 932 values: its handle, 930 values of −1 and a final 1, as in OrgPlus 4's empty orders. Org Plus for Windows 3.0 never makes one itself, so the two style files that have one, `Samples/OPS/3DGOLD.OPS` and `3DGRAY.OPS`, were saved by a program before it.

## Reading

A reader can ignore these records. A writer may leave them out: OrgPlus 4 makes object 0 again when it needs it. It reads only `0x2000`–`0x23E7`, so it drops an older program's `0x1000` records.

## Versions

| | Org Plus for Windows 3.0 | OrgPlus 4 | Microsoft's edition |
|---|---|---|---|
| ids | `0x1000`–`0x13E7` | `0x2000`–`0x23E7` | `0x1000`–`0x13E7` |
| object 0's values | 16-bit | 32-bit | |
| creates these objects | no: only its reader makes them, from records | yes: object 0 in every chart, and others it never saves | never |
| reads the records | `0x1000`–`0x13E7`, each into an object byte for byte | `0x2000`–`0x23E7` only | no: skipped like any unknown id |
| writes them | yes | yes | has the code, but never has an object to write |

So **a `0x1000` record is lost** when Microsoft's edition opens a file and saves it.

## Evidence

- The objects are of class `0x6F` in the program's object store. An object has a 16-byte header, with its size as a `u32` at `0x0A`; a record holds the object from `0x10`.
- Org Plus for Windows 3.0's `OPW.EXE` (16-bit; segment:offset): the `0x4003` record loop (seg12:1108) sends an id from `0x1000` to `0x13E7` (tested at seg12:1574) to seg12:0FC2, which creates object *id* − `0x1000` of class `0x6F` with the record's length + `0x10` and copies the payload into it. No other code creates a class-`0x6F` object or reads one, except the writer (seg9:5E92, called from the `0x4003` save at seg9:66A0), which stops at the first *n* ≥ 1000 and fails with error `0x5DE` when an object is `0xFFFF` bytes or more.
- The 1995 build writes them at `0x469CDD`, with the same header and the same tests. Its reader has no test against `0x13E7` or `0x13E8`.
- OrgPlus 4's `Opw32.exe` writes object *n* of class `0x6F` as record `0x2000 + n`, with the object's data from offset `0x10` (`0x47AE9F`). Its reader (`0x4A184E`) accepts only ids `0x2000`–`0x23E7`.
- OrgPlus 4's object 0 (`Opw32.exe`, from the Amounts source `AMTAPI.C`): `0x401866` gets object 0 of the document, or creates it at `0xE90` bytes, and stores its handle in the first value (`0x4018EA`). `0x40190E` empties it: the flag 1 and every other value −1. `0x4019E8` sets a place in the order and clears the flag; `0x401AB5` adds to a field's list of dependents. `0x4064D0` (`AMTS.C`) builds the order, and on a cycle `0x4067C4` empties it and shows string 9041 ("…circular reference among formulas…"). `0x406A45` recalculates: nothing when the flag is set (`0x406AC3`), else the whole order (`0x4073B0`) or, when one field changed, that field's list (`0x40745C`).
- OrgPlus 4's other class-`0x6F` objects, ids 1100, 1101, 1110 and 1111, hold dialog state (sorting, copying, finding: `0x53045B`, `0x45365F`, `0x493B7A`, `0x4977A3`); the writer stops before them (`0x47AF12`).
- All 46 charts and styles of OrgPlus 4 have record `0x2000`, 3728 bytes, with every value −1 and the flag 1: `OrgPlus4_Charts_AreTheClassicFormat`, `test_orgplus4_preserved_objects_are_32_bit`.
- Every such record in OrgPlus 4's charts has the 32-bit layout, and none has an id from `0x1000`: `test_orgplus4_preserved_objects_are_32_bit`, `PreservedObject_32BitRange_IsPreserved`.
