# `0x4023` EmbeddedDocument, `0x00AA` EmbeddedDocumentData

OrgPlus 5's chart in its own format, compressed and stored inside a file of this format. The rest of the file is a preview for older programs.

| | `0x4023` EmbeddedDocument | `0x00AA` EmbeddedDocumentData |
|---|---|---|
| Length | section | ≤ 65280 |
| Found in | `0x4002`, after the canvas | `0x4023` |
| C# | `OrganizationChartSubstream`, read by `OrgPlus5Document.Read` | `EmbeddedDocumentDataRecord` |

## Layout

An OrgPlus 5 file:

```
0x0004  DocumentHeader           what the file is
0x0003, 0x0002                   writer id 2, versions 1001 and 1010
0x4001
    0x4002
        0x4005 ... 0x6005        global info: one field, Name; 0x0FFD version 34
        0x4003 ... 0x6003        the preview: one box and one picture
        0x4023  EmbeddedDocument
            0x00AA ...           the document, gzip-compressed, in chunks of at most 0xFF00 bytes
        0x6023
    0x6002
0x6001
0x0D0B  WriterNote               how the file was written (from build 5.0.99)
0x0FFF  Footer
```

**The preview** is a chart any reader of the format can open: one box saying "This chart was created in OrgPlus 5 and cannot be edited in OrgPlus 4.", a return and "Please upgrade.", and one drawing shape holding a [packed bitmap](0x0085-picture-data.md) of the chart. Its canvas has none of the default records ([`0x0053`, `0x0054`, …](../structure.md#defaults)).

**The document** is the `0x00AA` data joined and decompressed (gzip). It is one of two kinds:

| Signature | Layout |
|---|---|
| `ovx`, NUL | the [document header](0x0004-document-header.md) up to offset 48, a `u32` length, then that many bytes of property stream |
| `ov5`, NUL | the property stream; the earliest builds |

An `.ovx` file is the same document, except that only the property stream is compressed: the header, the `u32` length of the compressed stream, then the gzip data.

When the chart has a password the document is encrypted after compression, and the [writer note](0x0d0b-writer-note.md) says " Protected.". This reader can't decrypt it.

## The property stream

❓ The property stream isn't decoded. What is known:

- It is a series of tagged values. Integers are packed by their first byte: `C0`–`FF` is one byte, −1 to −64 (`0xC0 | (−n − 1)`); `80`–`BF` starts two bytes, big-endian, 0 to `0x3FFF`; `00`–`3F` starts four bytes, big-endian, plus `0x4000`.
- A stream starts `EF 80 00`; `EF` (−48) is a tag of its own.
- Many values follow their tag as plain little-endian data: `EA` and an `i32`, `C6` and an `f64`. Which tag holds what depends on the class of the object being written, so decoding it means reading each class's writer.

## Reading

OrgPlus 5 opens the document and ignores the preview. It decrypts and decompresses it as the [`0x0004`](0x0004-document-header.md) flags say. Other programs see only the preview. OrgPlus 4 reads only the canvas and the chart sections, `0x4003` and `0x4005`, and drops everything else, this section included. the 1995 build opens it with the conversion message ("Change the size of some boxes", "Unwrap text in fields", "Remove all text following a <return> from positions"), draws the box and the picture, and drops the `0x4023` section, which its document reader doesn't handle.

## Versions

| | OrgPlus 5 | OrgPlus 4 | Microsoft's edition |
|---|---|---|---|
| writes the document | yes | no | no |
| reads it | yes | no: it opens the preview | no |

## Evidence

- `HCOpx5.dll` 5.0.137 writes the section (`0x1011C9F0`): it saves the project to a stream on global memory in format 7 (through the project's virtual method at `+0x128`), compresses it with `_XCompressStream` from `HCOPsm.dll`, encrypts it with `_XProtectStream` when the chart's property `0x49C` is a string, and writes `0x00AA` records through the record writer `0x1011B920`.
- The packed integers are written by `0x1010BB10` and read by `0x1010C8C0`; `0x1010CA00` reads one and adds `0x3F`. The classes are named by their run-time type information: `OV5::CWriter` (vtable `0x101685A0`), `OV5::CReader`, `OPX::CWriter` (`0x10168AC0`), `OPX::CReader`.
- In every one of OrgPlus 5's 68 sample charts and templates the document decompresses, and in an `ovx` document the length at 48 is the rest of it: `test_orgplus5_keeps_its_document_beside_a_preview`, `OrgPlus5_Charts_HoldTheirDocument`. Six of them are `ov5` documents from builds without the note, and two from build 5.0.99. `Acme_Computers.opx`: 30952 bytes compressed, 65864 decompressed, a stream of 65812. `Infoquest.ovx`: 75882 bytes of gzip after its header.
- `OPX::CReader` in `HCOpx5.dll` reads the section at `0x1011C540`, decrypting when the header's flag `0x10` is set and decompressing when `0x4000` is (`0x1011C5A4`–`0x1011C5DE`).
- OrgPlus 4's `Opw32.exe` reads the records before `0x4002` at `0x4A0E16`, which handles `0x0001`–`0x0003` only and refuses a `0x0003` offset 2 above 1004 (error `0x5E4`, `0x4A0FA6`; OrgPlus 5 writes 1001). Its body loop (`0x4A0832`–`0x4A08FC`) reads every item until `0x6001` and acts on `0x4003` (`0x4A1226`) and `0x4005` (`0x4A1010`) only. Neither `OPOpx.dll` nor `dllopw.dll` has these ids.
- The 1995 build opens `Tutorial1.opx` and draws the picture with `StretchDIBits` and the box's first line: `test_orgplus5_preview_opens_in_the_1995_build`.
- C#: `Document_IsJoinedAndDecompressed`, `Document_Ov5_HasNoHeader`, `Document_OvxFile_CompressesOnlyTheBody`, `Document_Encrypted_Throws`.
