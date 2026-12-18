# `0x0085` PictureData

A chunk of a picture stored as plain data: a metafile, or a bitmap pasted from the clipboard.

| | |
|---|---|
| Length | variable |
| Found in | `0x4008`, `0x400E` |
| Status | program only |
| C# | `PictureDataRecord` |

A picture is one or more of these, followed by a [`0x0080` PictureSize](0x0080-picture-size.md). See [Pictures](../pictures.md).

## Layout

| Offset | Type | Field | |
|---|---|---|---|
| 0 | u16 | picture id + 1 | Ignored on read. |
| 2 | u16 | **length of the data** at offset 16 | See the warning below. |
| 4 | u16 | chunk count | In the first chunk, the number of chunks including this one. Otherwise 0. |
| 6 | u16 | **picture kind** | 0 or 1. The reader refuses other values. |
| 8 | i16[4] | a rectangle: left, top, right, bottom | Used for kind 1. |
| 16 | u8[] | data | |

## Picture kind

| Kind | The picture's size comes from |
|---|---|
| 1 | the width and height of the rectangle at offset 8 |
| 0 | the `u32`s at offsets 4 and 8 of the first chunk's **data** |

A pasted bitmap is kind 0. Its data is the clipboard's packed bitmap, which starts with a `BITMAPINFOHEADER`, so those two `u32`s are `biWidth` and `biHeight`.

A metafile pasted over a picture in a box is kind 1. Its data is a Windows metafile as `GetMetaFileBitsEx` gives it, starting with the `METAHEADER`, and the rectangle is 0, 0, width, height in view units, from the clipboard's `METAFILEPICT` extents ([pictures](../pictures.md#pasting-over-a-picture-in-a-box)).

## The length is read as signed

> ⚠️ The reader takes offset 2 as a **signed** 16-bit number. A chunk of 32 768 bytes or more reads as negative, and the file is refused: "Unable to open file" (code 13).

The program itself writes chunks of up to 65 000 bytes, so **it can't reopen its own larger pictures**. In `Samples/Generated/Picture`, it refuses `PasteLarge` and `PasteScaled`.

In box text the refusal says "You have exceeded MSO's maximum number of characters per box (32,000)." instead.

- A writer should keep each chunk's data to 32 767 bytes or fewer.
- A reader should treat the field as unsigned.

## Reading

Each `0x0085` after the first must follow its predecessor directly, or the file is refused: "File has a bad bitmap data format."

## Evidence

- The reader is at `0x4911BF`, for picture fields and picture shapes alike. It keeps each chunk as a store object of the chunk's length, taken as a signed 16-bit number, plus `0x28` bytes, and copies the data into it with that length. From 32,768 bytes the object is too big to allocate, or, from 65,496, small with a negative length to copy. It reads only the first chunk's count of chunks, and stops at a chunk that isn't `0x0085` with code `0x5ED`. `GroupReader` refuses these pictures in box texts and shapes; with them it refuses the two samples the program refuses, of 21,462 recorded charts (`OpenedTests`).
- Kind 1 is picture class `0x6D` and kind 0 class `0x6E`.
- `Samples/Generated/Picture/BoxMetafile` holds a 72-byte metafile pasted over a picture in a box: one chunk, offsets 0–15 `01 00 48 00 01 00 01 00 00 00 00 00 90 00 48 00` (kind 1, rectangle 0, 0, 144, 72), then the metafile unchanged. A 32 762-byte metafile in one chunk reopens; a 32 776-byte one is refused.
