# `0x0FFF` Footer

The last record of the file: two checksums of everything before it.

| | |
|---|---|
| Length | 10 |
| Found in | the last 14 bytes of the file |
| Required | yes: "File appears to be damaged (Bad CRC)." |
| C# | `FooterRecord` |

## Layout

| Offset | Type | Field |
|---|---|---|
| 0 | u16 | cb = 10 |
| 2 | u16 | **sum**: the sum of every byte before the footer, modulo 2¹⁶ |
| 4 | u16 | **rotxor**: a rotate-and-XOR checksum of the same bytes |
| 6 | u32 | the footer's own file offset: the file length less 14. Never read. |

The algorithm, and what the program does when the checksums don't match, are in [the container](../container.md#footer).

The footer is found from the end of the file, not by parsing. Bytes between the root section's end and the footer are [slack](../container.md#slack-bytes), and count towards both checksums.
