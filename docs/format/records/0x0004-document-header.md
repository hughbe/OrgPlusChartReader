# `0x0004` DocumentHeader

The first record of an OrgPlus 5 file: what the file is, and a copy of the header of the document it holds.

| | |
|---|---|
| Length | 24, or 58 or more: 48 and the five strings |
| Found in | the header, first, before `0x0003` |
| C# | `DocumentHeaderRecord`; `OrgPlus5Document.Header` for the document's own copy |

## Layout

| Offset | Type | Field | |
|---|---|---|---|
| 0 | u32 | **flags** | `0x10` the document is protected by a password; `0x4000` it is compressed; `0x8000` the file has a preview picture. `0xC000` in every sample. The document's own header has its signature, `ovx` and a NUL, here. |
| 4 | u16 | **kind** | 5 a chart (`.opx`), 6 a template (`.opxt`), 7 a document file (`.ovx`) |
| 6 | u16 | **template type** | for a template only, what it makes: 0 a whole chart's design, 1 a box and its staff, 2 a branch. 0 in anything else. |
| 8 | u32 | ❓ | `0x000101F2` (498 and 1) in every file: a constant the writer stores |
| 12 | i64 | **hierarchy id** | the id of the chart's current hierarchy; −1 for none |
| 20 | i32 | **office count** | the number of offices in the chart, over all its scenarios; 0 in a template |
| 24 | i32 | ❓ | the hierarchy's: −1, 0, 1 or 4 |
| 28 | i32 | ❓ | the hierarchy's: −1, 0, 1 or 4 |
| 32 | f64 | **created** | an OLE date: days since 30 December 1899. 0 for none. |
| 40 | f64 | **modified** | the same |
| 48 | | ❓ **five strings** | each a `u16` count of UTF-16 units that includes a terminator that isn't stored, then the units. Properties of the chart's style. The first four are empty in every sample; the fifth is "Example" in four sample charts and empty in the rest. |

A 24-byte record stops after offset 20, and has no dates.

## What the values mean

**Template types.** OrgPlus 5 calls them `ETemplateType`. It picks one from the folder a template is saved to: My Templates for a chart's design, its `Box` subfolder for a box and its `Branch` subfolder for a branch. Assistant, CEO, Manager and Staff are box templates; Tree and the _N_ Level ones are branch templates.

**Offices** aren't boxes: a chart of 53 boxes from OrgPlus 4 records 47. ❓ Which boxes have no office of their own.

**Offsets 24–47** belong to the hierarchy: with none they are −1, −1 and no dates.

## Reading

OrgPlus 5 reads it before the [document](0x4023-embedded-document.md), for its flags, and keeps offsets 4–23 (4–47 from a record of 48 bytes or more). After the document it gives the block at 24–47 back to the hierarchy whose id is at 12. It never reads the strings. A file without the record is read as flags 4, kind 1, `0x000100F2` at 8 and −1 at 12, 16 and 20. ❓ What kinds 1 and 2 are.

The 1995 build skips it: before `0x4002` it reads only `0x0001`–`0x0003` ([structure](../structure.md#what-a-reader-must-find)). So does OrgPlus 4.

## Versions

| | OrgPlus 5, builds before 5.0.99 | OrgPlus 5, 5.0.99 and later | everything else |
|---|---|---|---|
| `0x0004` | 24 bytes | 58 bytes or more | absent |

## Evidence

- OrgPlus 5's 68 sample charts and templates all begin with it: 6 of 24 bytes (the files with no [writer note](0x0d0b-writer-note.md)), 58 of 58 and 4 of 72. Kinds and template types: 16 `.opx` files of kind 5 and type 0; 52 `.opxt` files of kind 6, 20 of type 0, 18 of 1 and 14 of 2. `Infoquest.ovx` has kind 7.
- Offsets 4–47 equal the document's header in every file that has both: `test_orgplus5_keeps_its_document_beside_a_preview`. The document's header is written by `OV5::CWriter` (`0x1010E390` in `HCOpx5.dll`, which writes the signature at `0x1010E442`).
- `HCOpx5.dll` writes this record at `0x10143879`–`0x10143BE1`, inside `0x10143710`, which `OPX::CWriter`'s end routine (`0x1011CCD0`) calls. Its values come from the project's header routine (`0x100F95B0`):
  - flags: `0x4000` always (`0x101438AC`), `0x8000` with a preview (`0x10143919`), `0x10` when the chart's property `0x49C`, its password, is a string (`0x100F9617`);
  - the template type only for kind 6 (`0x100F9627`–`0x100F963F`). `_XSaveProjectAsTemplate` (`0x10031490`) picks it from the folder (`0x1002B4B0`), and each type has its own builder (`CBoxDsnTemplateBuilder` `0x1002C550` sets type 1; `0x10031390` type 2; `0x1002D690` type 0). The folders are `OrgPlus5.exe`'s (`0x433E30`): My Templates, `Box` and `Branch`. `OP5Wizard.dll` reads the type back (`CApplyTemplateFile::GetTemplateType`, `0x10013F20`);
  - `0x000101F2` at 8 (`0x100F9649`);
  - the current hierarchy's (an `XChHierarchy`) id at 12 (`0x100F971F`–`0x100F975B`), and its 24-byte block at 24 (`0x100F975E`);
  - the office count, the sum over the project's scenarios (`CScenario`) of their offices (`COffice`), not of their positions (`CPosition`) (`0x100F9652`–`0x100F96FB`); 0 for a template (`0x100F965D`);
  - the five strings from the chart's style (`CProjectStyle`) (`0x100F99CD`–`0x100F9A7E`), written at `0x10143974`–`0x10143BA8`.
- `OPX::CReader` reads it in its second pass (`0x1011BD9D`–`0x1011BE2E`). The defaults for a file without it are set at `0x1011BED2`–`0x1011BEFA`, and the block goes back to the hierarchy at `0x6001` (`0x1011BE60`–`0x1011BEAB`).
- OrgPlus 4's `Opw32.exe` reads only `0x0001`–`0x0003` before `0x4002` (`0x4A0E16`).
- Dates: `Infoquest.opx` was created 13 June 2004 and `Tutorial3.opx` 6 April 2004.
- C#: `DocumentHeader_IsDecoded`, `DocumentHeader_Short_HasNoDates`, `OrgPlus5_Charts_HoldTheirDocument`.
