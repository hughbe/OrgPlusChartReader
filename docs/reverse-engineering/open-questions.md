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
| ❓ The measurements of the Org Plus layout styles other than the columns (12, 16, 22): 1, 7, 8, 9, 15, 18, 19 and the assistant styles | [layout styles](../format/layout-styles.md#the-org-plus-styles) | Measuring them in the harness, as the columns were. The program can lay them out. |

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

None known for the eight layout styles of Microsoft's edition. For the Org Plus columns:

| Question | Where | What would settle it |
|---|---|---|
| ❓ Why the program puts some charts one unit to the side of where the rules centre them: under shaped or thick-bordered boxes, and with a style 22 group two levels below another | [columns](../rendering/columns.md#what-differs-from-style-2) | Finding what the chart's reach counts, for example by tracing the centring's extent. |
| 🟡 How far a style 22 line beside a single box with groups below reaches, and the mirrored lines' reach with pens other than the default | [columns](../rendering/columns.md#what-differs-from-style-2) | Packing these columns beside a row with pens of 1 to 8, as the column line's reach was measured. |

## The harness

From its own list of next steps:

1. control flow into callees, and floating point, in the taint trace;
2. CI for the harness tests;
3. a writer in C#, checked by having the program open what it writes and save it back unchanged.
