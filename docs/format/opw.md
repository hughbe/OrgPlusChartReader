# The `.OPW` format

The file of Org Plus for Windows before OPX: the program's own object store, written to disk as it stands. It isn't a record stream like OPX, so reading one needs a reader of its own.

| | |
|---|---|
| Extension | `.OPW` |
| Written by | Org Plus for Windows 1.0 and 2.0 🟡 (Org Plus for Windows 3.0 calls it "OPW 1.0 format") |
| Opened by | Org Plus for Windows 3.0; the 1995 build has the same code |
| Signature | `02 00 FF FF`, then a `u32` 0 |
| C# | not read |

## What the file is

Org Plus keeps an open chart in an **object store**: a file of numbered blocks, each holding one object, keyed by a class and an id. A chart opened from OPX is loaded into a new store in a temporary file. An `.OPW` file *is* such a store: Org Plus for Windows 3.0 copies it to its temporary file and opens the copy as the chart's store, with no conversion.

The objects are the program's internal structures, written byte for byte. Their layouts are the program's, not a file format's, and they hold values that mean nothing outside the program, such as memory handles and pointers.

## Layout

### The header

| Offset | Type | Field |
|---|---|---|
| 0 | u16 | 2 |
| 2 | i16 | −1 |
| 4 | u32 | where the store starts in its file: 0 for a file of its own |
| 8 | u16 | flags. ❓ Bit 2 is tested on opening; the 1995 build's stores have 9. |
| 10 | | 🟡 counts and sizes |
| 24 | 14 bytes each | the directory: blocks with ids −1, −2 and −3, as in the block lists below |

The header is 202 bytes. A store whose offset 0 isn't 2 or offset 2 isn't −1 is refused, and so is one whose offset 4 isn't where the program looked for it.

### Blocks

🟡 Everything in the store after the header is a block, at a multiple of 64 bytes, with a 16-byte header:

| Offset | Type | Field |
|---|---|---|
| 0 | i16 | for an object, its id; for a class list, the class; −1, −2, −3 for the store's own blocks |
| 2 | i16 | for an object, its class; −1 for a class list; −4 for the store's own blocks |
| 4 | u16 | 0 |
| 6 | u32 | the block's own offset |
| 10 | u32 | the block's size, header included |
| 14 | u16 | 1 |
| 16 | | the contents |

🟡 Block −1 lists the classes, and each class's block lists its objects, in the same form: a `u16` count, then a 14-byte entry for each:

| Offset | Type | Field |
|---|---|---|
| 0 | u16 | the class, or the object's id |
| 2 | u32 | the offset of its block |
| 6 | u32 | the size of its block |
| 10 | u32 | a pointer, meaningless on disk |

❓ Block −3 is large (3,228 bytes in the 1995 build's preferences store) and is 🟡 the map of free space. Block −2 is 18 bytes and ❓.

### The objects

Org Plus for Windows 3.0 loads a chart from these objects of class `0x64`:

| Id | What |
|---|---|
| `0x64` | the document. Its first `u16` is its version, below. |
| `0x6E`, `0x6F`, `0x69` | ❓ |

Class `0x67` holds field definitions: in the 1995 build's preferences store, object `0x64` of class `0x67` holds the four field names Name, Title, Comment 1 and Comment 2. The rest of the classes are those the program uses for an open chart ([object classes](../reverse-engineering/program.md#object-classes)).

❓ The layouts of the objects. They would need an `.OPW` file to check against: none has been seen.

### Versions of the document

The document's version is 5 in Org Plus for Windows 3.0. Opening a store with version 2, 3 or 4 upgrades it a step at a time; a store that doesn't end at 5 is refused.

## Reading

The C# reader doesn't read `.OPW` files. A reader would find block −1 through the header's directory, then each class's list and each object's block, and would have to decode the document and the objects it points to, which only an `.OPW` file can show.

To tell an `.OPW` file from OPX, check the first four bytes: `UOCF` for OPX, `02 00 FF FF` for a store.

## Versions

| | Org Plus for Windows 3.0 | The 1995 build |
|---|---|---|
| opens `.OPW` | yes, in the same Open dialog entry as OPX | yes: its reader for the extension is the same code |
| saves `.OPW` | no. A chart opened from one is saved as OPX, to a new file with the extension `.OPX` | no |
| keeps a chart in a store | yes | yes |

Saving a chart opened from `.OPW` tells the user: "This file will be saved in the OPX format to a new file with the name: …".

The same store holds the 1995 build's preferences (`MSOPREFS.232` in the temporary folder) and its open chart (`OPW0001.TMP`). Org Plus for Windows 3.0 also accepts a store as the native data of an OLE object ([embedding](embedding.md#microsoft-organization-chart-10)).

## Evidence

In Org Plus for Windows 3.0's `OPW.EXE` (addresses are segment:offset; [the program](../reverse-engineering/program.md#org-plus-for-windows-30)):

- `OEMOPENCHART` calls `16:446A`, which maps the extension to a kind with the strings at `DS:0x0A63`: `OPW` 3, `TAB` 6, `OPS` and `OPX` 2, `ORG` 4, `TXT` 5, anything else `0x63`, which `16:8060` then sniffs. Kinds 2 and 3 both go to `16:40A2` and then `16:329E`, the document opener.
- `16:329E` creates a temporary file (`GetTempFileName` with prefix `OPWTMP`, `16:2D1A`). For OPX it creates a store there (`10:7E70`) and reads the chart into it with the OPX reader (`16:1A4C`). For kind 3 it opens the user's file (`OpenFile` mode `0x22`, then `0x40` read-only), copies it whole to the temporary file (`16:07D8`), opens the copy as the store (`10:7F26`) and loads the document from it (`16:0E5C`).
- `16:0E5C` gets the class `0x64` objects `0x64`, `0x6E`, `0x6F` and `0x69`, and upgrades the document's version: 2 with `23:9C14`, 3 with `23:6F3A`, 4 with `23:8BDA`; anything that isn't then 5 is error `0x2718`.
- The store opener `10:793C` seeks to the store's offset in its file, reads 202 (`0xCA`) bytes into the store's descriptor (`DS:0x40A0`, `0xCA` bytes each) and returns error 7 unless offset 0 is 2 and offset 2 is −1, and error 6 unless offset 4 is the offset it sought to. It then tests bit 2 of offset 8.
- Saving a chart opened from `.OPW`: `16:66FD` builds string 88 with the extension `OPX` (`DS:0x0A81`). Strings 60 ("Org Plus For Windows files must be saved with a file extension of OPW") and 92 ("Saving this file in OPW 1.0 format …") are in the program, but nothing found loads them.
- The block layout is read from the 1995 build's preferences store, which the harness flushes when the program starts (`C:\TEMP\MSOPREFS.232`, 10,284 bytes): header `02 00 FF FF 00 00 00 00 09 00 …`; directory entries at 24 for blocks −1 (at `0xF40`, 102 bytes), −2 (`0xE00`, 18) and −3 (`0x100`, 3,228); block −1 lists classes `0x64`–`0x68` and `0x6F`; class `0x64`'s list (`0xE40`) has objects 1 (`0x1000`, 2,072 bytes), `0x67` and `0x70`; class `0x67`'s object `0x64` (`0x1D80`, 2,188 bytes) holds the field names.
- The 1995 build opens `.OPW` with the same routine. A file of garbage named `CHART.OPW` gets "Unable to open file. It is probably not an Org Plus file."; its own temporary store, copied while the chart was still open and so not yet flushed, gets "Unable to open file. You may be out of memory or disk space". `test_the_1995_build_refuses_an_opw_file_that_is_not_a_store`.
