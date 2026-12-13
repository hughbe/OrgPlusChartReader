# `0x1000`–`0x13E7` Preserved records

Records Org Plus writes back unchanged. What they hold isn't known.

| | |
|---|---|
| Length | variable; 1864 bytes in both samples |
| Found in | `0x4003`, after the drawing shapes |
| C# | `OrganizationChartRecord` with id `PreservedObject` |

## What is known

After the drawing shapes, the writer saves the contents of every object of a particular kind as it stands. Object number *n* (0–999) becomes record `0x1000 + n`.

Both style files of Org Plus for Windows 3.0, `Samples/OPS/3DGOLD.OPS` and `3DGRAY.OPS`, have one, with id `0x1000`, and none of its four sample charts does. Both are a `u16` that differs between them (20702 and 21534), 1860 bytes of `FF`, then a `u16` 1. 🟡 That looks like a bitmap with every bit set.

## Versions

| | Org Plus | Microsoft's edition |
|---|---|---|
| creates these objects | 🟡 yes | never |
| reads the records | 🟡 yes | no: skipped like any unknown id |
| writes them | yes | has the code, but never has an object to write |

So **a `0x1000` record is lost** when Microsoft's edition opens a file and saves it.

❓ What a preserved record holds. The writing code is shared with the full Org Plus, which presumably fills these objects itself. Org Plus for Windows 3.0 is such a program, but a 16-bit one that the harness can't run, so finding out means reading its code.

## Evidence

The objects are of class `0x6F` in the program's object store.
