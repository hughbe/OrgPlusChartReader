# The container

How bytes are framed into records and sections, and how the file is checked. What the records mean is in [the structure](structure.md).

```
+-----------------------------+
| "UOCF"  (4 bytes)           |  signature
+-----------------------------+
| records and sections ...    |  header records, then the root section 0x4001
+-----------------------------+
| slack bytes (usually none)  |
+-----------------------------+
| footer record 0x0FFF        |  last 14 bytes of the file
+-----------------------------+
```

## Signature

The file starts with the four ASCII bytes `UOCF` (`55 4F 43 46`). The program compares them without regard to case.

## Items

After the signature the file is a sequence of items. Each starts with a `u16` id:

| Id | Kind | What follows the id |
|---|---|---|
| `0x0000`–`0x3FFF` | record | `u16` length, then that many payload bytes |
| `0x4000`–`0x5FFF` | section start | nothing; the section's items follow |
| `0x6000`–`0x7FFF` | section end | nothing; the id is the start id + `0x2000` |

Sections nest. An end marker closes the innermost open section.

A record is never empty. The program writes every item through one routine, which writes the id and then, only if the length isn't zero, the length and the data. A section marker is that routine called with a length of zero.

When reading, the program treats any id with bit `0x4000` set as a section marker.

### Extended length

A length of `0xFFFF` is an escape: the real length follows as a `u32`, and the payload after that.

The program never writes it. When reading, it refuses an extended length above `0xFFFE` with "MS Organization Chart does not support OPX opcodes with lengths greater than 64K". 🟡 The escape is for other editions that allow larger records.

### Unknown records

The program skips what it doesn't know. Each section's reader is a loop that reads an item, handles the ids it knows and ignores the rest until it meets its own end marker. So a record in the wrong section is ignored, not refused.

It also doesn't check a record's length against the layout it expects. It reads the fields it wants from a 64 KB buffer holding the payload, so a short record's missing fields are whatever the buffer held before.

### Where reading stops

Reading stops at the root section's end marker, `0x6001`. The footer is found from the end of the file, not by parsing on.

## Footer

The last 14 bytes of the file are the [`0x0FFF` Footer](records/0x0fff-footer.md) record. With `F` the file length less 14:

| File offset | Type | Value |
|---|---|---|
| `F + 0` | u16 | id `0x0FFF` |
| `F + 2` | u16 | length 10 |
| `F + 4` | u16 | cb 10 |
| `F + 6` | u16 | **sum** |
| `F + 8` | u16 | **rotxor** |
| `F + 10` | u32 | `F` |

Both checksums cover the bytes `[0, F)`: the signature, every item and any slack bytes.

```c
uint16_t sum = 0, rotxor = 0;
for (size_t i = 0; i < F; i++) {
    sum    += data[i];                                   // modulo 2^16
    rotxor ^= data[i];
    rotxor  = (uint16_t)((rotxor << 1) | (rotxor >> 15)); // rotate left by 1
}
```

**The program enforces them.** When it opens a file, straight after checking the signature, it:

1. takes the last 14 bytes as the footer, from the file's length;
2. computes both checksums over everything before them;
3. checks that the record there is `0x0FFF`;
4. compares both checksums.

If any of that fails it refuses the file with "File appears to be damaged (Bad CRC)." It never reads the footer's own offset field.

So a file edited by hand, without its checksums rewritten, won't open in the program. A reader of our own can warn instead.

## Slack bytes

The footer normally follows the root section directly. Two samples, `Simple.opx` and `Box/Name1.opx`, have extra bytes in between: the tail of an earlier, longer save of the same file, including its stale footer. The program overwrites a file in place without truncating it, then writes the new footer at the end.

A reader must skip slack bytes but include them in the checksums.

## Limits

The reader enforces these:

| Limit | Value |
|---|---|
| record length | `0xFFFE` bytes |
| fields | 30 (indexes 0–29); a field index outside that range is ignored |
| field label | 255 characters |
| text of a box field, title part or text box | 29 000 bytes (`0x7148`) including its style runs, at 80 bytes a run; longer text is cut |
| palette entries | 255 |
| lines in a box template | 30 |
| fields placed by a box template | 30 |

The program's own editing limits are 100 boxes in a group, 50 levels, and a chart of 22 × 17 inches. It also refuses to open a chart that [lays out too large](reading.md#maximum-chart-size).

## Evidence

- The item writer is `WriteRecord(file, id, length, data)` at `0x46EA6A`. Its 104 call sites are every record the program can write.
- The checksum routine is at `0x4C0880`, the check on open at `0x4974E2`, and the shared record-header reader at `0x494089`. To write the footer the program re-reads what it has written in `0xFFFE`-byte chunks.
- The rotate-and-XOR checksum was first found from the files alone: pairs of samples that differ by one byte differ in that word by `rol16(old ^ new, distance from the footer)`. Both checksums match in every sample.
