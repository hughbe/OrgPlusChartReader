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

❓ In a protected file from Org Plus, offset 4 probably holds the password data. How it is stored can't be found from the 1995 build, whose only password code is the check that refuses the file. Org Plus for Windows 3.0 refuses such a file with the same message, so the protected files came from another edition. It needs a protected file, or that edition's program.
