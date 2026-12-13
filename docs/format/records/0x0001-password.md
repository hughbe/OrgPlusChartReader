# `0x0001` Password

Says whether the chart is password-protected. Microsoft's edition can't open a protected chart.

| | |
|---|---|
| Length | 144 |
| Found in | the top level |
| C# | `PasswordRecord` |

## Layout

| Offset | Type | Field | |
|---|---|---|---|
| 0 | u16 | cb | 144 |
| 2 | u16 | password flag | Non-zero means the chart is protected. The program always writes 0. |
| 4 | u8[140] | leftover data | Never written by the program: whatever its scratch buffer held. That is the banner text when a [banner](0x0d0a-banner.md) was written, and zeros otherwise. |

## Reading

A non-zero flag refuses the file: "A password is required to open this file. MS Organization Chart does not support password entry."

## Versions

Org Plus for Windows 3.0 writes the record as the 1995 build does: the flag 0, and offset 4 left as its scratch buffer, which holds the banner text it has just written. It has no password code but the refusal, with the same message.

❓ In a protected file, offset 4 probably holds the password data. Neither program can show how it is stored, so the protected files came from another edition. It needs a protected file, or that edition's program.

## Evidence

- Org Plus for Windows 3.0's writer (`OPW.EXE` `9:550D`) sets offsets 0 and 2 of its buffer (`DS:0x0388`) to 144 and 0 and writes 144 bytes as record `0x0001` (`9:552B`), just after writing the banner from the same buffer (`9:54E3`).
