# `0x0D0B` WriterNote

A note OrgPlus 5 writes after the root section, saying how it wrote the file.

| | |
|---|---|
| Length | var |
| Found in | after the root section (`0x6001`), before the footer |
| C# | `WriterNoteRecord` |

## Layout

| Offset | Type | Field |
|---|---|---|
| 0 | string | the note: ASCII, NUL-terminated |

The note is a series of phrases, each starting with a space:

| Phrase | When |
|---|---|
| ` Preview.` | always: the chart records are a preview ([the embedded document](0x4023-embedded-document.md)) |
| ` Version 5.1.0.` | the form the chart is stored in: 5.1.0 is a preview beside the document. Build 5.0.137 also has 4.1.0, for a chart saved in OrgPlus 4's format, and 5.0.0, which it writes in one mode of its writer |
| ` Embeded ovx.` | the document is an `ovx`. From build 5.0.120: builds 5.0.107–5.0.111 write `ovx` documents without saying so. |
| ` Compressed.` | the document is compressed |
| ` Protected.` | the document is encrypted |
| ` Build 5.0.123.0` | the build that wrote the file |

For example " Preview. Version 5.1.0. Embeded ovx. Compressed. Build 5.0.123.0".

## Reading

A reader that stops at the end of the root section reads this as stale bytes before the footer. The C# reader takes it as a record when it fills that space exactly, so stale bytes are never read as a note.

No program reads it. The 1995 build and OrgPlus 4 read records only until the root section ends, and only checksum the bytes after it. OrgPlus 5 skips it too.

## Versions

| | OrgPlus 5 from 5.0.99 | earlier OrgPlus 5 | everything else |
|---|---|---|---|
| `0x0D0B` | written | absent | absent |

## Evidence

- `OPX::CWriter`'s end routine in `HCOpx5.dll` (`0x1011CCD0`) builds the note from the phrases, which are strings of the DLL (" Preview." at `0x10143682`, " Embeded ovx." at `0x1011CA89`, " Compressed." at `0x1011CAC0`, " Protected." at `0x1011CB34`, the build at `0x1011CD25`). It writes the root section through `0x10143710`, then the note (`0x1011CD60`, through the record writer `0x1011B920`, which adds it to the checksums), then the footer (`0x1011CDAD`).
- The version: the chart writer (`0x101436D3`) adds " Version 4.1.0." (`0x10169138`) and then writes the chart in OrgPlus 4's format (`0x1013CE70`). The document's writer (`0x10131350`) takes " Version 5.0.0." (`0x10168F38`) and adds 1 to its 12th character unless the writer's mode is 1, giving " Version 5.1.0.", then writes the document (`0x1011C9F0`). That routine adds " Embeded ovx." when the project has been saved as an `ovx`.
- Nothing reads it: `0xD0B` appears only at that one push in `HCOpx5.dll`, and in none of OrgPlus 5's other programs or OrgPlus 4. OrgPlus 5's top-level handler (`0x1011BC70`) handles only `0x0D0A`, `0x4001` and `0x6001` above id 4. OrgPlus 4 stops at `0x6001` and checks the footer by seeking to 14 bytes before the end (`0x4AC1B3`).
- The 1995 build reads none of a note's bytes and checksums all of them, traced on three of OrgPlus 5's charts: `test_the_1995_build_never_reads_a_writer_note`.
- The notes of OrgPlus 5's samples: builds 5.0.99 (2 files), 5.0.107 (3), 5.0.108 (30), 5.0.111 (12), 5.0.120 (2), 5.0.123 (5), 5.0.124 (4), 5.0.125 (1) and 5.0.127 (3), each " Preview. Version 5.1.0." and " Compressed.", with " Embeded ovx." from 5.0.120; 6 files have none. `test_orgplus5_keeps_its_document_beside_a_preview`.
