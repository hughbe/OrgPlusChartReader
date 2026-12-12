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
| ❓ The `.OPW` format, and the rest of the text importer's column matching | [older formats](../format/versions.md#older-formats) | Sample files; for text, scripting a drag in the `OPWPASTELIST` control. |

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

The C# importer matches the 1995 build on every generated sample and on all 390 random charts the program imports (`OrgImportTests`).

| Question | Where | What would settle it |
|---|---|---|
| ❓ Which charts are too large to import | [importing](../format/org.md#importing) | The program refuses a chart whose layout would exceed "the MS Organization Chart size limit (22 x 17 inches)": eight of the random corpus charts (`001-0039`, `0079`, `0082`, `0143`, `0180`, `0267`, `0339` and `0388`), with 6 to 14 records each. Finding the test in the program, and laying out the chart with the C# layout to apply it, would let the importer refuse them too. |
| ❓ Which orphans sharing an id stop the import | [the tree](../format/org.md#the-tree) | Records A (1), N (21, manager 1), B (21, manager 18), C (30, manager 21) are refused with an empty message, though the manager id 21 names N and so the orphan B has no subordinates; with B before N the chart imports. Harness probes of where the reader resolves manager ids for orphans. |
| ❓ Why corpus chart `001-0029` crashes the 1995 build | [importing](../format/org.md#importing) | The program reads memory at `0xBB17DA14` from `0x0042AB41` while importing it; a trace from there back to the record that sets the address. |
| ❓ Hidden boxes and assistants several levels deep | [hidden boxes](../format/org.md#hidden-boxes) | Random trees of up to four levels mixing hidden boxes and assistants (a generator like the corpus's, with hidden boxes and assistants anywhere) match in all but about 3 in 100. The shapes left: an all-hidden group whose first hidden box has assistants, with later hidden boxes in the group (the order of the boxes that end below the silent position); a hidden box with assistants beside others with subordinates (one line); and branches the program loses altogether, all its boxes but the top one in one case. Tracing `0x408ED3`, which moves the assistants after the deletes, and `0x4191F5` for an assistant group would settle them. |

## The harness

From its own list of next steps:

1. control flow into callees, and floating point, in the taint trace;
2. CI for the harness tests;
3. a writer in C#, checked by having the program open what it writes and save it back unchanged.
