# `0x4022` Reports, `0x00A8` ReportsLength, `0x00A7` ReportsData

The chart's reports, which OrgPlus 5 keeps when it saves a chart in OrgPlus 4's format.

| | `0x4022` Reports | `0x00A8` ReportsLength | `0x00A7` ReportsData |
|---|---|---|---|
| Length | section | 4 | ≤ 65280 |
| Found in | `0x4003`, last, after `0x4016` | `0x4022`, first | `0x4022`, after `0x00A8` |
| Status | OrgPlus 5 only; no sample has them | | |
| C# | `OrganizationChartSubstream`; `OrgPlus5Report.Read` reads the reports | `ReportsLengthRecord` | `ReportsDataRecord` |

## Layout

```
0x4022  Reports
    0x00A8  u32 length      of the data that follows, all chunks together
    0x00A7  data            in chunks of at most 65280 bytes
    0x00A7  ...
0x6022
```

A chart without reports has the section with nothing in it.

## What the values mean

The data, joined, is every report of the chart as one block, little-endian. 🟡 This form is read from the program's code; no file with reports has been seen.

```
u32  0xFD0100FD
i32  number of reports
     i32  length of the report
     the report
```

**A report:**

| Type | Field | |
|---|---|---|
| u32 | signature | `0xFE0106FE`. The reader also takes older forms, which leave out some fields. |
| i32, text | name | its length, then one byte to a character with no terminator |
| i32, list | groups | for each: i32 field, a text style, i32 option 0, 1 or 2 (❓ what it chooses) |
| i32, list | columns | for each: i32 field, a text style |
| i32, list | sorting | for each: u8 a flag (❓ which direction it stands for), i32 field |
| | filter | a condition, below |
| i32, list | summaries | one for each group and one for the whole report, below |
| u8, u8 | ❓ | two options |
| | styles | four text styles |
| u8 | ❓ | an option |

A field is its index in the chart's list of fields.

**A text style** is a `u8` 1 for none, or a `u8` 0, a `LOGFONTA` (60 bytes), a `u32` colour and a `u32` that is always `0x00FFFFFF`.

**A summary** is an `i32` field, −1 for the whole report, then five lists: total, average, minimum, maximum, and one that is always empty. Each list is an `i32` count, that many `i32` fields, and a text style.

**A condition** is a tree. Each node starts with an `i32` kind:

| Kind | | Followed by |
|---|---|---|
| 0 | no condition | |
| 1 | two conditions joined | i32 operator, two nodes |
| 2 | not | one node |
| 3 | a comparison | i32 operator, two nodes |
| 4 | a field's value | i32 field |
| 5 | a constant | u16 type, then the value: 5 an `f64`, 8 UTF-16 text with a terminator, 11 a `u8` truth value |
| 6 | whether a field is hidden | u8 truth value, i32 field |

## Reading

OrgPlus 5 allocates the length, joins the chunks, and makes the reports from them once it has that many bytes. OrgPlus 4 has no code for these ids. The 1995 build's canvas reader doesn't handle the section, so it skips it ([what each section reader handles](README.md#what-each-section-reader-handles)).

## Versions

| | OrgPlus 5 | OrgPlus 4 | Microsoft's edition |
|---|---|---|---|
| writes them | when it saves a chart in OrgPlus 4's format, not in a preview | no | no |
| reads them | yes | no | no |

## Evidence

From the code: no sample has the section.

- `HCOpx5.dll` 5.0.137 writes `0x4022` after `0x6016` (`0x10141EDA`). When the project's collection of reports (`0x100FEC50`) isn't empty it asks the application for them as a byte-array variant (`0x10141F5D`), then writes `0x00A8` (`0x10141F96`) and `0x00A7` chunks of up to `0xFF00` bytes (from `0x10141FC0`). `0x6022` (`0x10142023`) and `0x6003` follow.
- It reads the length at `0x10124A2A` and each chunk at `0x10124932`, which passes the whole block back to the application (`0x101249E2`).
- The two methods of the application are `CChartAppImpl::ConvertReports` in `OrgPlus5.exe` (vtable `0x4C313C`, `+0x20` to write and `+0x24` to read), imported by name.
- `Opw32.exe` has neither `0x4022` nor `0x6022` in its code.
- The form is `OPViewCtrl.dll`'s: `CChartAppImpl::ConvertReports` writes it at `0x10049DD0` and reads it at `0x1004B4E0`. A report is written at `0x10046190`, its groups at `0x10042040`, columns at `0x10041E60`, sorting at `0x10041DD0`, summaries at `0x10045DD0`, conditions at `0x10043720`, a hidden-field condition at `0x10043220`, and a text style at `0x1003EE10`. `0x1003EB60` names the four summaries.
- C#: `Reports_AreRecognised`, `Reports_AreDecoded`.
