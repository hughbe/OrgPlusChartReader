# `0x4022` Reports, `0x00A8` ReportsLength, `0x00A7` ReportsData

The chart's reports, which OrgPlus 5 keeps when it saves a chart in OrgPlus 4's format.

| | `0x4022` Reports | `0x00A8` ReportsLength | `0x00A7` ReportsData |
|---|---|---|---|
| Length | section | 4 | ≤ 65280 |
| Found in | `0x4003`, last, after `0x4016` | `0x4022`, first | `0x4022`, after `0x00A8` |
| Status | OrgPlus 5 only; no sample has them | | |
| C# | `OrganizationChartSubstream` | `ReportsLengthRecord` | `ReportsDataRecord` |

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

The data, joined, is every report of the chart as one block of bytes, in OrgPlus 5's own form. The records only carry it. ❓ The form isn't decoded.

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
- C#: `Reports_AreRecognised`.
