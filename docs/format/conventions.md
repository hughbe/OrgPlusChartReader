# Conventions

## Types

All integers are little-endian.

| Type | Size |
|---|---|
| `u8`, `char` | 1 byte |
| `u16`, `i16` | 2 bytes |
| `u32`, `i32` | 4 bytes |
| `RBG4`, `RGB4` | 4 bytes: a colour, [below](#colours) |
| string | text ending in a NUL byte |

Offsets in field tables count from the start of a record's **payload**, after its 4-byte header.

**cb.** Many fixed-size records begin with a `u16` that repeats the payload length. The tables call it `cb`. It always equals the record length.

## Strings

A string ends in a NUL byte, which the record length includes. When the program reads one, its length is the record length less one, whatever the bytes are.

The code page is set by [`0x0020` PageInfo](records/0x0020-page-info.md) offset 14:

| Value | Code page |
|---|---|
| 1 | ANSI (Windows-1252) |
| 0 | the OEM (DOS) code page, which the program converts with `OemToCharA` |

Every sample uses ANSI and contains only ASCII.

`OemToCharA` converts from code page 437 to Windows-1252 as Windows converts any text, so a character Windows-1252 lacks becomes its best fit, not `?`: the box-drawing lines become `¦`, `-` and `+`, and `ß` stays `ß`. 74 of the 128 OEM bytes above 127 have no character of their own in Windows-1252. The C# reader converts the same way, through .NET's code-page encoder, which uses Windows's tables.

## Colours

The program holds a colour as a 32-bit value `0xHHBBGGRR`: a Windows `COLORREF` with a high byte `HH`. `HH = 0xFF` means "use the default colour". A file stores a colour in one of two ways:

| Encoding | Used for | Byte 0 | Byte 1 | Byte 2 | Byte 3 |
|---|---|---|---|---|---|
| **RBG4** | box fill, border, shadow, line, shape fill, background, palette | red | **blue** | **green** | flag |
| **RGB4** | text colours ([text-style](records/0x0061-text-style.md) properties `0x03`, `0x0A`, `0x0B`) | red | green | blue | `HH` |

The swapped order of RBG4 is a quirk of the program's writer, which copies bytes 0, 2 and 1 of the colour value. Yellow is `ff 00 ff`, purple `80 80 00`, and the fill of the 3D Gold style `c0 00 c0`.

**The RBG4 flag byte** is 1 when the colour is the default (`HH = 0xFF`) and 0 otherwise. Only box fills, shape fills, the background and palette entries ever set it; border, shadow and line records always write 0. When it is 1, the writer puts the program's default fill colour in the three colour bytes.

**The `HH` word.** Most RBG4 colours are followed, somewhere in the record, by a `u16` holding `HH`. That is why a default fill reads `ff ff ff 01 … ff 00`, and why a shape border has a 9 after its colour.

**Reading.** The program rebuilds a colour from the three colour bytes. For box fills, the background and palette entries, a flag byte of 1 means the default colour. It never reads an `HH` word, so a reader only needs the flag byte.

## Units

Coordinates and distances are in **view units**: 1/VIEWUNITS inch. [`0x0021` ViewUnits](records/0x0021-view-units.md) sets VIEWUNITS, and it is 144 in every file the program writes, so a view unit is 1/144 inch, or half a point.

When the program reads a file it converts each measurement to its own 1/144-inch unit: `value × 144 / VIEWUNITS`.

Half points explain the line thicknesses: the default of 2 is 1 point, and the largest on the menu, 12, is 6 points.

Drawing coordinates are measured from the top left of the page, with y increasing downwards.
