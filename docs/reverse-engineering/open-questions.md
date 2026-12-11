# Open questions

What isn't known, and what would settle each. Remove an item when a finding answers it.

Most of what is left can't be answered from the 1995 build, because it concerns features that build doesn't have. Those need another program or more files ([analysing another version](../format/versions.md#analysing-another-version)).

## Needs another edition or build

| Question | Where | What would settle it |
|---|---|---|
| ❓ How a password is stored | [`0x0001`](../format/records/0x0001-password.md) offset 4 | A protected file, or an Org Plus program. The 1995 build's only password code is the check that refuses the file. |
| ❓ What a preserved record holds | [`0x1000`](../format/records/0x1000-preserved.md) | An Org Plus program. |
| ❓ Print time codes other than `#` | [`0x0FFC`](../format/records/0x0ffc-print-time-code.md) | Files from Org Plus Advanced. |
| ❓ Which Org Plus versions write the older form of OPX that `0x0FFC` marks | [versions](../format/versions.md#an-older-opx-format) | Files from them. |
| 🟡 How the formula scopes evaluate | [`0x0013`](../format/records/0x0013-formula.md) | Running Org Plus. The expansions of the scope names come from reading the walkers, not running them. Re-enabling the recalculation routine in the harness wouldn't help: this build's reader never loads a formula, so no chart it opens has one. |
| ❓ The labels of the two lists in the exclude-amounts dialog | [`0x0099`](../format/records/0x0099-field-flags.md) | An Org Plus program, or its help. |
| 🟡 `0x0FFD` offset 0: a record version, 4 then 8? | [`0x0FFD`](../format/records/0x0ffd-global-info.md) | The later build, or more builds' files. |
| 🟡 A picture's crop offset | [`0x0080`](../format/records/0x0080-picture-size.md) offset 18 | A file from an edition that crops pictures. |
| ❓ Whether the later build lays out or draws anything differently | [versions](../format/versions.md#the-1995-build-and-the-later-build) | Identifying and running it. |
| ❓ The `.ORG` records, the `.OPW` format, and the rest of the text importer's column matching | [older formats](../format/versions.md#older-formats) | Sample files; for text, scripting a drag in the `OPWPASTELIST` control. |

## Values the program stores but never uses

Each is read from the file, kept and written back, and nothing else. None of the 4,803 menu command ids sets them either. 🟡 They are probably used by the full Org Plus.

| Value | |
|---|---|
| [`0x0042`](../format/records/0x0042-group-layout.md) offset 2 | a stored stem position |
| [`0x0051`](../format/records/0x0051-box.md) offset 24 | a value kept with the box |
| [`0x0020`](../format/records/0x0020-page-info.md) offset 20 | the sixth spacing value. Every instruction that touches it only sets, copies, saves or loads it. |
| [`0x0FFD`](../format/records/0x0ffd-global-info.md) offset 6 | a document flag. Read only by property `0x74`, which nothing asks for. |

The harness's taint trace agrees: all four are saved but not used.

## Needs Windows

| Question | Where | What would settle it |
|---|---|---|
| 🟡 Whether the rasteriser's pixels are Windows's | [rasterising](../rendering/rasterising.md) | Playing the program's recorded GDI calls through real GDI to make bitmap goldens. |
| ❓ What `ReleaseCapture` returns during the print-time-code conversion on a real Windows 95, which decides whether such a chart opens | [`0x0FFC`](../format/records/0x0ffc-print-time-code.md) | Opening such a chart on Windows 95. |
| 🟡 Which face replaces a font that isn't installed | [text](../rendering/text.md#faces) | It depends on the machine's font list. |

## Layout and drawing

Every sample, the whole corpus and every probe set match the C# layout. The only charts that don't are ones the program draws from values it never sets: a text list's or stacked box with both template markers on one line ([text](../rendering/text.md#lines-outside-the-markers)), and an assistant style on an ordinary group ([layout styles](../format/layout-styles.md#an-assistant-style-on-an-ordinary-group)).

| Question | Where | What would settle it |
|---|---|---|
| ❓ Where a frame ends for the lines inside a box, when a marker stands in the middle of a template line | [lines inside boxes](../rendering/drawing.md#lines-inside-boxes) | `0x42A5D6` counts the frame's lines up to the box's `+0x28`, which differs between boxes with one template: 0 or 1 in `li_Generated_Style_MarkersEncloserGivesOrdinaryWidth_2`. It is set at `0x42AE93` by a pass from `0x42AA80` that compacts the box's lines, dropping those whose fields show nothing and taking one off the frame's end for each dropped before it; reading that pass's other cases (`0x42AD18`) and where `+0x28` starts (25 at `0x42A349`). 24 charts of the `li` probes, all with markers in mid-line and lines after fields. |

## The harness

From its own list of next steps:

1. control flow into callees, and floating point, in the taint trace;
2. CI for the harness tests;
3. a writer in C#, checked by having the program open what it writes and save it back unchanged.
