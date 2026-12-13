# `0x0FFC` PrintTimeCode

An Org Plus record that Microsoft's edition accepts but never writes. It does two unrelated jobs, depending on where it is. The program's name for it is a "print time code".

| | |
|---|---|
| Length | variable |
| Found in | `0x4005` (global info), and `0x4008` (box text) |
| Status | read only |
| C# | `PrintTimeCodeRecord` |

## In the global info section: a marker of an older format

Only its presence matters. The contents are ignored. It changes how two things are read:

- a [connector](0x0055-connector.md)'s segment offsets of 0 are treated as missing and replaced by 10;
- a group made only of assistants is given one more box than its [`0x0041`](0x0041-group.md) says, because older files don't store the silent position that ends an assistant group.

## In a box's text: a head-count code

Here it follows the `0x0011` of a Name or Text field and holds a code string.

The reader acts only on a code that starts with `#`:

| Code | Meaning |
|---|---|
| `#S…` or `#s…` | show this box's branch head count here, without the manager |
| `#…` | show this box's branch head count here |
| anything else | ignored |

`#` is an **Org Plus Advanced** head-count code.

### What the program does with one

When a `#` code was read from a chart that another edition wrote, the open routine converts it:

1. It creates two amount fields, numbered 28 and 29, labelled "CntBrnMgr" and "CntBrnNoMgr".
2. It gives them the [formulas](0x0013-formula.md) `@cnt(brn, …)`, which counts every box in the branch including the one at its head, and `@cnt(bre, …)`, the same without that box.
3. For each field carrying a code, in every box, it clones the box's template. In the clone the field's slot shows field 28, or field 29 for an `#S` code. The box is switched to the clone, and boxes with the same template and choice share one clone.

It then reports: "Print time codes were encountered in your file, and their fields have been replaced by counts."

### In the 1995 build the counts never appear

Two things stop them.

**The conversion's return value is wrong.** The routine ends by showing the message and returns without reloading its result, so the result is whatever the message helper last left in a register: the return value of `ReleaseCapture`. When that is non-zero the open fails with "Unable to open file. You may be out of memory…" (code 1). ❓ Whether a real Windows 95 returns 0 there isn't known; the harness returns success, and the open fails.

**Nothing computes the counts.** With that returning 0 the chart opens, the coded fields are emptied and their boxes switched to the clones. But the recalculation routine is disabled in this build, so the count fields stay empty. They aren't saved either, so the box text is simply lost.

## Versions

| | Org Plus Advanced | Org Plus for Windows 3.0 | Microsoft's edition (1995 build) |
|---|---|---|---|
| writes `0x0FFC` | yes | never | never |
| head-count codes | shown as counts | converted to count fields, which it then works out | converted, but the counts never appear |

Print time codes are a feature of Org Plus Advanced alone. Org Plus for Windows 3.0 has the same conversion as Microsoft's edition, return value and all, and its help says an Advanced chart's counts "will not be updated" there. Unlike Microsoft's edition it then works the formulas out, so the count fields are filled, unless the return value fails the open. ❓ What its `ReleaseCapture` leaves there: in Windows 3.1 the function returns nothing.

❓ Org Plus Advanced may have print time codes other than `#`. Org Plus for Windows 3.0's help names only `#`, which counts a box's subordinates, and both Windows programs act on no other.

## Evidence

- The open routine for the conversion is at `0x498AE4`, and the message helper at `0x49C6F9`. The exported `OPACountFn` ("OPA count") does step 3.
- The reader sets a program-wide flag for a `#` code, then text flag `0x400` if the second character is `S` or `s`, and `0x800` otherwise. `OPACountFn` clears both.
- The same routine handles box flag `0x800` ([`0x0051`](0x0051-box.md) offset 14), and also runs when any box had that offset set.
- The recalculation routine is at `0x50763A`.
- Org Plus for Windows 3.0's `OPW.EXE` has the same message, and its help (`OPW.HLP`) says: in Org Plus Advanced "#" is a print-time code that counts a box's subordinates, and an Advanced chart's numbers stay in its boxes in Org Plus for Windows but aren't updated. None of its six files has a `0x0FFC`.
- In `OPW.EXE` (segment:offset): the writer writes `0x0FFD` (`9:5DEF`) but nothing writes `0x0FFC`. The global info reader sets the older-format flag `DS:0x054C` for it (`12:0C09`); the box-text reader (`12:419F`, `12:40A4`) acts on a Name or Text field's code starting `#`, setting `DS:0x0556` and text flag `0x400` for `#S`/`#s`, else `0x800`. When the writer id isn't 4 (`12:097D` sets `DS:0x0552`), the open routine calls the conversion `12:D2F2` (`12:0713`) if `DS:0x0556` or `DS:0x0558` is set. It makes the two fields labelled from strings 1560 and 1561 ("CntBrnMgr", "CntBrnNoMgr"), with formulas set by `24:62CE` (function 2, scope 2) and `24:6322` (function 2, scope 3), runs `OPACOUNTFN` (`12:CEC4`) over the boxes (`5:BDA4`) and ends with string 131 through `13:64D0`, which returns what `ReleaseCapture` left in `AX`. The open then works the chart out (`12:9A84`).
- The 1995 build's conversion gives its fields the same formulas: `0x5074B7` and `0x5074F0` set function 2 with scope 2 and 3.
