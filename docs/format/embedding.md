# Embedded charts

Microsoft Organization Chart is an OLE server: Word, Excel and PowerPoint documents hold its charts as embedded objects. An embedded chart is a complete chart file inside a stream of the object's storage.

| | |
|---|---|
| Class | `{E4C18D40-1CD5-101C-B325-00AA001F3168}`, ProgID `OrgPlusWOPX.4` (`OrgChart` for whichever version is current) |
| Stream | `CONTENTS` |
| Contents | a `u32` length, then a complete chart file of that length |
| User type, format | `OrgPlus.4`, the clipboard format `ORGPLUS.4` |
| C# | `EmbeddedChart` |

## The object's storage

An embedded object is a storage in an OLE compound file ([MS-CFB]). The program keeps the chart in one stream of it, `CONTENTS`:

| Offset | Type | Field |
|---|---|---|
| 0 | u32 | n: the chart's length |
| 4 | n bytes | the chart, as a file of it holds it: `UOCF` to the footer, checksums included |

These are the same bytes as the [`ORGPLUS.4` clipboard format](clipboard.md#what-is-offered). The chart is written by the program's ordinary save, so it carries [`0x0091`](records/0x0091-embedded-size.md), the size the host gave the object.

The program also writes the storage's class id, and its user type and clipboard format, which OLE keeps in the storage's `\x01CompObj` stream. The host adds its own streams beside them, such as OLE's `\x01Ole` and a cached picture of the chart (`\x02OlePres000`), which a reader without the program can show instead.

**Loading.** The program opens `CONTENTS` for reading, reads the length, refuses a length under 12, and reads that many bytes as a chart file.

**An OLE 1 object.** Without `CONTENTS`, the program opens `\x01Ole10Native`, the stream an OLE 1 object's native data is kept in, skips its first 4 bytes (the native data's size, which OLE writes) and reads the same length and chart after them. Saving such an object writes `CONTENTS` and deletes `\x01Ole10Native`, so it becomes an OLE 2 object.

## Microsoft Organization Chart 1.0

The program registers version 1.0's class, `{00041943-0000-0000-C000-000000000046}` (ProgID `MSOrgChart.1`, "Microsoft Organization Chart 1.0"), as not insertable and converted automatically to its own (`AutoConvertTo`). Version 1.0 was an OLE 1 server, so its objects keep their data in `\x01Ole10Native`, where version 2.0 looks for it. 2.0 reads it as a length and a chart, as above.

Org Plus for Windows 3.0, also an OLE 1 server, registers the classes `OrgChart`, `MSOrgChart.1` and `OrgPlusChart`, so it serves 1.0's objects as its own. Its native data is one of two things:

- **an OPX chart:** a `u32` length, then the chart file, as 2.0 reads it. This is what it gives a host;
- **an [object store](opw.md):** the store file alone, with no length before it. It takes this from a host when bytes 4–7 aren't `UOCF`, and loads it as it does an `.OPW` file.

🟡 So 1.0's native data is one of these two. A reader should check bytes 4–7 for `UOCF` and treat anything else as an object store, which it can't read. ❓ Which 1.0 wrote: no 1.0 object has been seen ([open questions](../reverse-engineering/open-questions.md)).

The program also registers a third class, `{654C2A40-71B6-11CE-A850-444553540000}`, named `OPWNoLink`, with the same data formats but no link formats.

## OrgPlus 5

HumanConcepts' OrgPlus 5 embeds its charts as `OrgPlus5.Chart` objects, class `{F1846B8F-7D4B-4451-A35A-23800C29D2E0}`. The object's storage holds:

| Stream | What |
|---|---|
| `Contents` | the chart file alone, with no length before it: an OrgPlus 5 file, a preview with OrgPlus 5's [embedded document](records/0x4023-embedded-document.md) |
| `PRINT` | a picture of the chart |
| `ObjInfo`, `Ole` | OLE's own |

OrgPlus 5 puts a chart in a PowerPoint slide as drawn shapes, not as an object.

## Where hosts keep objects

| Host | Where an object's storage is |
|---|---|
| Word 97–2003 (`.doc`) | a storage `ObjectPool/_nnnnnnnnnn` |
| Excel 97–2003 (`.xls`) | a storage `MBD` followed by 8 hex digits, in the root |
| PowerPoint 97–2003 (`.ppt`) | not a storage: an `ExOleObjStg` record (type `0x1011`) in the `PowerPoint Document` stream holds a whole compound file of it. With the record's instance 1 that file is compressed: a `u32` uncompressed size, then a zlib stream ([MS-PPT] 2.10.34) |
| Office Open XML (`.docx`, `.xlsx`, `.pptx`) | a package part under `embeddings/`, usually `oleObjectN.bin`, holding a compound file whose root storage is the object's |

## Reading

To find a document's charts, walk every storage and look for a `CONTENTS` stream whose first 4 bytes are a length of at least 12 that fits the stream, followed by `UOCF`, or, for OrgPlus 5, a stream that starts with `UOCF` itself. Stream names are compared ignoring case. Don't rely on the class id alone: an object converted from another class, or copied by a host that doesn't keep it, still holds a chart. Look in `\x01Ole10Native` too, after its 4-byte size. A stream of either class that doesn't hold this format's chart is version 1.0's native data.

`EmbeddedChart.Find` does this for a compound file, an Office Open XML package, the clipboard block and a chart file, opening PowerPoint's `ExOleObjStg` records and package parts as compound files in turn.

## Evidence

- Saving into a storage: `0x51D02E`, the save behind the `Embed Source` format, takes the host's `IStorage`. Given one built in the harness (`test_an_embedded_chart_is_a_contents_stream_holding_the_clipboard_block`), after Select All and Copy in `Lots.opx`, it calls `CreateStream("CONTENTS", 0x1011)` (`STGM_CREATE | STGM_SHARE_EXCLUSIVE | STGM_WRITE`), writes 3,078 bytes into it, a length of 3,074 and the chart, the same bytes `GetData` gives as `ORGPLUS.4`, then `WriteClassStg` with `{E4C18D40-…}` (at `0x530320`) and `WriteFmtUserTypeStg` with the `ORGPLUS.4` format and `OrgPlus.4`.
- The object's `IPersistStorage`: `InitNew` at `0x51DCC8` creates `CONTENTS` (mode `0x1012`) and writes the class and user type; `Load` at `0x51DD83` opens `CONTENTS` (`0x12`, `0x51DDCB`) or else `\x01Ole10Native` (`0x51DDF2`), setting `+0x40` for the latter, and reads with `0x51C6D4`; `Save` at `0x51DE7C` writes `CONTENTS` through `0x51C8B1` and, when `+0x40` is set, calls `IStorage::DestroyElement` on `\x01Ole10Native` (`0x51DF9B`). `0x51C6D4` reads 4 bytes and drops them when `+0x40` is set, reads the length, refuses one under 12 (`0x51C746`) and reads the chart into a global block of length + 4.
- The registry entries the program writes are strings at `0x52C538` to `0x52D448`: the 2.0 class with `ProgID`, `VersionIndependentProgID` `OrgChart`, `InProcHandler` `OLE2.DLL`, `DataFormats\GetSet` (`OrgPlus.4`, `Embed Source`, metafile, `Object Descriptor`, `Link Source`, `Link Source Descriptor`); `MSOrgChart.1` with `NotInsertable` and `AutoConvertTo` the 2.0 class; `OPWNoLink`.
- Org Plus for Windows 3.0 (`OPW.EXE`, segment:offset): `OLES_GETDATA` (`18:97EE`) answers the native format (`DS:0x1486`) with `18:7062`, which saves the chart as OPX to an `OPWTMP` temporary file (`9:5100`) and returns a block of its length as a `u32` and the file. `OLES_SETDATA` (`18:9A4E`) gives native data to `18:6D2A`, which compares bytes 4–7 with `UOCF` (`lstrcmpi`, `DS:0x14D6`): if they match it reads the OPX (`16:7848`); if not `16:7CB0` writes the whole block from offset 0 of the document's temporary store file, opens that as the store (`10:7F26`) and loads the chart from it (`16:0E5C`). The class names are strings at `DS:0x0D20`–`0x1570`, with special handling for a host named "Microsoft PowerPoint".
- Where hosts keep objects is from Microsoft's specifications: [MS-DOC] (the `ObjectPool` storage), [MS-XLS] (`MBD` storages), [MS-PPT] 2.10.34 (`ExOleObjStg` and its compressed form) and ECMA-376 (package parts under `embeddings/`). A real Word document, OrgPlus 5's `Acme_Computers.doc`, keeps its charts in `ObjectPool` as [MS-DOC] says; no host document holding a Microsoft Organization Chart object has been seen.
- OrgPlus 5's own sample `Acme_Computers.doc`, from its installer, holds four objects, in storages `ObjectPool/_1151754419` to `_1151754443`, each of class `{F1846B8F-…}` with `PRINT`, `ObjInfo`, `Contents` (54,641 to 55,625 bytes, starting `UOCF`) and `Ole`; its field codes say `EMBED OrgPlus5.Chart`. Its `Design_Leaders.ppt` has no `ExOleObjStg` record. `AnOrgPlus5Object_KeepsTheChartAloneInContents` builds the same layout.
- The C# reader was checked against compound files written by an independent implementation of [MS-CFB] (the harness's, in progress), with charts in the mini stream and in ordinary sectors, an OLE 1 object, a package part and compressed and uncompressed PowerPoint records; `EmbeddingTests` builds the same cases.
- Each of `Acme_Computers.doc`'s four charts opens and holds an OrgPlus 5 document: `OrgPlus5_EmbeddedInWord_Opens`.
