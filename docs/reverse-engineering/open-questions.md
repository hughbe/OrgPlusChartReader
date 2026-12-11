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

Every sample and the whole corpus match the C# layout. These probe sets still find charts that don't:

| Question | Where | What would settle it |
|---|---|---|
| ❓ A text list's measure when its items have stacks or rows below (`tj_`, `tn_` probes) | [stacks](../rendering/lists-and-stacks.md#a-text-list-below) | Stacks of styles 6, 7, 9 and 19 over columns and text lists are settled. Counting a stack below a list item by its boxes' subtrees + *W* gives the program's right of the list, but its left (rectangles − *W*) moves frames that are fitted to that measure being unknown, so a box over such a list is still framed by the fitted rules |
| ❓ A top-level column, text list or hung column whose box has a hung column below (style 12, or style 22 under border 14 with an 8-wide pen) (`th31_` cases, 54 charts): the outline reaches up to ⌊*w*/2⌋ further left or right than ours; connectors (56 charts); template markers (10 charts) | [columns](../rendering/columns.md#how-far-a-column-reaches), [connectors](../rendering/connectors.md), [text](../rendering/text.md) | The program's measure of a hung column below a top-level box; narrowing the others to the smallest chart that differs |
| ❓ Enclosers in columns and enclosures nested in enclosures (`th32_`, `th33_`, `th34_` probes, 113 charts): a box enclosing a style 19 or 33 group in a style 2, 5 or 12 column, with wide names, stands a unit off the program's place; style 7 and 9 stacks over enclosers over enclosers frame differently; a hairline encloser over a column with a pen of 1 to 4 centres its group a unit left | [enclosed stack](../rendering/lists-and-stacks.md#enclosed-stack-style-19) | The frame *F* and *k* of each pass, read at `0x4203F4` |
| ❓ Nested enclosures whose widths settle over several passes (`th6_*_19_*` probes, 102 charts): the program lays the chart out again each time an enclosing box grows (`0x421A80`), and a box can keep a width from an earlier pass | [box size](../rendering/box-size.md#stacked-boxes) | Modelling the passes: the level table, which box set each level, and when a level that shrank is worked out again (`0x43F098`) |

## The harness

From its own list of next steps:

1. control flow into callees, and floating point, in the taint trace;
2. CI for the harness tests;
3. a writer in C#, checked by having the program open what it writes and save it back unchanged.
