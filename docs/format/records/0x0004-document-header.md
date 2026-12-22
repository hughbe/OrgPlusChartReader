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
| 4 | u16 | **kind** | what kind of file it is, [below](#what-the-values-mean): 5 a chart (`.opx`), 6 a template (`.opxt`), 7 an OrgViewer chart (`.ovx`) |
| 6 | u16 | **template type** | for a template only, what it makes: 0 a whole chart's design, 1 a box and its staff, 2 a branch. 0 in anything else. |
| 8 | u32 | **format version** | `0xF2`, then the minor and the major version: `0x000101F2`, version 1.1, in every file |
| 12 | i64 | **refreshable hierarchy id** | the id of the hierarchy that was imported from a data source and can be refreshed from it; −1 for none |
| 20 | i32 | **office count** | the number of offices in the chart, over all its scenarios; 0 in a template |
| 24 | i32 | **import id** | which of the imports saved on the computer that made the chart it came from; −1 for none |
| 28 | i32 | **unique field id** | the field that identifies a person when the chart is refreshed; −1 for none |
| 32 | f64 | **imported** | when it was imported, as an OLE date: days since 30 December 1899. 0 for none. |
| 40 | f64 | **refreshed** | when it was last refreshed, the same way. The same as **imported** until the first refresh. |
| 48 | | **title**, **company**, **manager**, **contact info**, **comments** | five strings from the chart's Summary page, in that order. Each is a `u16` count of UTF-16 units that includes a terminator that isn't stored, then the units. |

A 24-byte record stops after offset 20, and has no dates.

## What the values mean

**Kinds.** OrgPlus 5 names eight on the General page of its Properties dialog:

| Kind | Name |
|---|---|
| 1 | OrgPlus 4.0 Chart |
| 2 | OrgPlus 4.0 Template |
| 3 | OrgViewer 2.0 Chart |
| 4 | OrgViewer 2.0 XML Chart |
| 5 | OrgPlus 5.0 Chart |
| 6 | OrgPlus 5.0 Template |
| 7 | OrgViewer 5.0 Chart |
| 8 | OrgViewer 5.0 XML Chart |

A file with this record is 5, 6 or 7.

**Template types.** OrgPlus 5 calls them `ETemplateType`. It picks one from the folder a template is saved to: My Templates for a chart's design, its `Box` subfolder for a box and its `Branch` subfolder for a branch. Assistant, CEO, Manager and Staff are box templates; Tree and the _N_ Level ones are branch templates.

**Offices** aren't boxes: a chart of 53 boxes from OrgPlus 4 records 47. The other positions are groups, most of them the assistants of a box, which draw no box, or a box that is there a second time at the top of its own sub-chart ([the chart](../property-stream.md#the-chart)).

**Format version.** OrgPlus 5 refuses a document whose low byte isn't `0xF2`, or whose major version is above 1.

**Refreshing.** OrgPlus 5's import wizard can keep an import so that the chart can be brought up to date from its data source later. Offsets 12 and 24–47 describe that import. A chart without one has −1, −1, −1 and no dates. The import's settings aren't in the file: the import id is the number of a record in OrgPlus's own database on that computer. OrgPlus can refresh a chart by itself when the time since **refreshed** passes an interval.

**Summary.** The author and the author's e-mail address, also on the Summary page, aren't in this record. The comments are "Example" in four sample charts, and every other string in the samples is empty.

## Reading

OrgPlus 5 reads it before the [document](0x4023-embedded-document.md), for its flags, and keeps offsets 4–23 (4–47 from a record of 48 bytes or more). After the document it gives the block at 24–47 back to the hierarchy whose id is at 12. It never reads the strings: the document has its own. A file without the record is read as flags 4, kind 1 (an OrgPlus 4 chart), `0x000100F2` at 8 and −1 at 12, 16 and 20.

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
  - `0x000101F2` at 8 (`0x100F9649`). The reader checks it at `0x1010AE70`, called at `0x1010CD5C`;
  - the id of the project's refreshable hierarchy (an `XChHierarchy`, at `+0x280` of the project) at 12 (`0x100F971F`–`0x100F975B`), and its 24-byte block (`+0x268`) at 24 (`0x100F975E`);
  - the office count, the sum over the project's scenarios (`CScenario`) of their offices (`COffice`), not of their positions (`CPosition`) (`0x100F9652`–`0x100F96FB`); 0 for a template (`0x100F965D`);
  - the five strings from the chart's style (`CProjectStyle`, properties `0x100`, `0x200`, `0x400`, `0x800` and `0x80`) (`0x100F99CD`–`0x100F9A7E`), written at `0x10143974`–`0x10143BA8`.
- The strings' names: `OrgPlus5.exe`'s Summary page (dialog 1073) binds its controls at `0x404960` and moves them to and from those properties at `0x407FE0`.
- The kinds' names: its General page picks one with a jump table (`0x406284`) on the kind less 1 (`0x405EDD`).
- The refresh block: `OP5Wizard.dll`'s exported `GetRefreshableHierarchy` (`0x100AE290`) looks up the hierarchy whose id is at 12, and `GetRefreshUniqueFieldId` (`0x100ADD70`) returns offset 28. When an import finishes, `0x1003071F`–`0x10030771` fills the block: the id and date that `CDbPidMgr::WriteRefresh` (`OPDatabase.dll` `0x100046D0`) gives the import's shortcut record, the unique field, and the same date again. After a refresh `OrgPlus5.exe` sets only the last date to the current time (`0x47918A`–`0x479223`). `0x4719FB`–`0x471A92` adds an interval to that date and compares the sum with the time now.
- `OPX::CReader` reads it in its second pass (`0x1011BD9D`–`0x1011BE2E`). The defaults for a file without it are set at `0x1011BED2`–`0x1011BEFA`, and the block goes back to the hierarchy at `0x6001` (`0x1011BE60`–`0x1011BEAB`).
- OrgPlus 4's `Opw32.exe` reads only `0x0001`–`0x0003` before `0x4002` (`0x4A0E16`).
- Samples: only `Infoquest.opx` and `Tutorial3`, `4` and `6.opx` have a refreshable hierarchy. `Infoquest.opx` was imported on 13 June 2004 and never refreshed; the tutorials were imported on 6 April 2004 and refreshed 38 minutes later: `test_orgplus5_header_describes_the_import_a_chart_can_be_refreshed_from`.
- The office count is the number of offices in the [property stream](../property-stream.md) of every sample: `test_orgplus5_property_stream`.
- C#: `DocumentHeader_IsDecoded`, `DocumentHeader_Short_HasNoDates`, `OrgPlus5_Charts_HoldTheirDocument`.
