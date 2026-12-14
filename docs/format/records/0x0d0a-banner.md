# `0x0D0A` Banner

A copyright notice at the very start of the file, built so that the DOS `TYPE` command prints it cleanly.

| | |
|---|---|
| Length | variable |
| Found in | the top level, straight after the signature |
| C# | `CopyrightRecord` |

## Layout

| Offset | Type | Value |
|---|---|---|
| 0 | u8[2] | `08 08` |
| 2 | string | "(c) Copyright 1992 Banner Blue Software Incorporated. … Banner Blue will aggressively pursue prosecution.\r\n\x1A" |

## How the trick works

The record's id bytes are `0A 0D`: a line feed and a carriage return. The two length bytes that follow would show as junk, so the payload opens with two backspaces that erase them on screen. Then comes the text, a `\r\n`, and `0x1A` (Ctrl-Z, which ends a file in DOS), then the NUL.

So `TYPE STYLE.OPS` prints "UOCF", a new line and a tidy copyright message, and stops.

## Reading

The program ignores the record.

## Versions

| Writer | Banner |
|---|---|
| the 1995 build | always written |
| `TEMPLATE.MSO`, `Samples/OPS/3DGOLD.OPS` | present |
| the later build (`Samples/*.opx`) | absent |
| Org Plus for Windows 3.0 | present |
| OrgPlus 4 | present, 354 bytes: "(c) Copyright 1992-2002 HumanConcepts LLC.", with no backspaces before it |
| OrgPlus 5 | absent: its files start with [`0x0004`](0x0004-document-header.md) |

When a banner is written, its text is also what is left in the unused bytes of the [`0x0001` Password](0x0001-password.md) record that follows.

## Evidence

The program builds the text from string resources `0x60F`–`0x615`.

OrgPlus 4's 46 charts and styles all have the same 354-byte banner, without the two backspaces; OrgPlus 5's 68 have none (`test_orgplus4_writes_the_classic_format`).
