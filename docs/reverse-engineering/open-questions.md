# Open questions

What isn't known, and what would settle each. Remove an item when a finding answers it.

Most of what is left can't be answered from the 1995 build, because it concerns features that build doesn't have. Those need another program or more files ([analysing another version](../format/versions.md#analysing-another-version)).

## Needs another edition or build

| Question | Where | What would settle it |
|---|---|---|
| ❓ How a password is stored | [`0x0001`](../format/records/0x0001-password.md) offset 4 | A protected file, or the program that wrote it. The 1995 build's only password code is the check that refuses the file, and Org Plus for Windows 3.0 refuses it the same way. |
| ❓ What a preserved record holds | [`0x1000`](../format/records/0x1000-preserved.md) | Reading Org Plus for Windows 3.0's code (`OPW.EXE`, 16-bit; `orgharness.orgplus3` unpacks it), which writes them. |
| ❓ Print time codes other than `#` | [`0x0FFC`](../format/records/0x0ffc-print-time-code.md) | Files from Org Plus Advanced, or its manual. Org Plus for Windows 3.0 names only `#`. |
| ❓ Which Org Plus versions write the older form of OPX that `0x0FFC` marks | [versions](../format/versions.md#an-older-opx-format) | Files from them. Org Plus for Windows 3.0 doesn't. |
| 🟡 How the formula scopes evaluate | [`0x0013`](../format/records/0x0013-formula.md) | Running Org Plus, or reading Org Plus for Windows 3.0's recalculation, which is switched on there. The expansions of the scope names come from reading the walkers, not running them. Re-enabling the recalculation routine in the harness wouldn't help: this build's reader never loads a formula, so no chart it opens has one. |
| 🟡 A picture's crop offset | [`0x0080`](../format/records/0x0080-picture-size.md) offset 18 | A file from an edition that crops pictures. |
| ❓ Whether the later build lays out or draws anything differently | [versions](../format/versions.md#the-1995-build-and-the-later-build) | Identifying and running it. |
| ❓ The `.OPW` format | [older formats](../format/versions.md#older-formats) | Sample files, or reading Org Plus for Windows 3.0's code, which opens them. |
| ❓ What Microsoft Organization Chart 1.0 keeps in an embedded object's `\x01Ole10Native` stream | [embedded charts](../format/embedding.md#microsoft-organization-chart-10) | A Word 6 or Office 4.x document holding a 1.0 chart. 2.0 reads the stream as a length and a chart file of its own format. |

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

## Importing `.ORG`

The C# importer matches the 1995 build on every generated sample and on all 390 random charts the program imports (`OrgImportTests`), and on about 460 random trees with hidden boxes, assistants and orphans. No question about the import is open.

## The harness

From its own list of next steps:

1. control flow into callees, and floating point, in the taint trace;
2. CI for the harness tests;
3. a writer in C#, checked by having the program open what it writes and save it back unchanged.
