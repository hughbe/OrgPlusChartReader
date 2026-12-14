# Open questions

What isn't known, and what would settle each. Remove an item when a finding answers it.

Most of what is left can't be answered from the 1995 build, because it concerns features that build doesn't have. Those need another program or more files ([analysing another version](../format/versions.md#analysing-another-version)).

## Needs another edition or build

| Question | Where | What would settle it |
|---|---|---|
| ❓ How a password is stored | [`0x0001`](../format/records/0x0001-password.md) offset 4 | A protected file, or the program that wrote it. The 1995 build and Org Plus for Windows 3.0 both only refuse the file, and both always write the flag 0. |
| ❓ Whether any edition writes preserved records other than object 0 | [`0x1000`](../format/records/0x1000-preserved.md) | Files from another Org Plus edition. Org Plus for Windows 3.0 and OrgPlus 4 save only object 0, the calculation order. |
| ❓ Print time codes other than `#` | [`0x0FFC`](../format/records/0x0ffc-print-time-code.md) | Files from Org Plus Advanced, or its manual. Org Plus for Windows 3.0 names only `#`. |
| ❓ Which Org Plus versions write the older form of OPX that `0x0FFC` marks | [versions](../format/versions.md#an-older-opx-format) | Files from them. Org Plus for Windows 3.0 has no code to write it. |
| 🟡 A picture's crop offset | [`0x0080`](../format/records/0x0080-picture-size.md) offset 18 | A file from an edition that crops pictures. |
| ❓ Whether the later build lays out or draws anything differently | [versions](../format/versions.md#the-1995-build-and-the-later-build) | Identifying and running it. |
| ❓ The objects inside an `.OPW` file, and the meaning of some of the store's header | [the `.OPW` format](../format/opw.md) | An `.OPW` file, from Org Plus for Windows 1.0 or 2.0. Org Plus for Windows 3.0's code shows that the file is its object store, but the objects are its internal structures. |
| ❓ OrgPlus 5's property stream: the chart itself | [`0x4023`](../format/records/0x4023-embedded-document.md#the-property-stream) | Reading `OV5::CWriter` and each class's writer in `HCOpx5.dll`, against the stream of a chart whose contents are known. |
| ❓ Offsets 8–31, 48–55 and the text of OrgPlus 5's document header | [`0x0004`](../format/records/0x0004-document-header.md) | The header writer `0x1010E390` in `HCOpx5.dll`, and the routine that writes `0x0004`, not yet found. |
| ❓ What a background's box alignment, gradient type and variant, aspect ratio and pattern colour change | [`0x4016`](../format/records/0x4016-backgrounds.md) | Reading the drawing routine in OrgPlus 4's `Common.dll` (`0x10001530`). |
| ❓ What the writer note's version and " Embeded ovx." say | [`0x0D0B`](../format/records/0x0d0b-writer-note.md) | Reading `OPX::CWriter`'s end routine (`0x1011CCD0`). |
| ❓ Record `0x00A7`, which `HCOpx5.dll` writes (`0x10141FD8`) but no sample has | [OrgPlus 5](../format/versions.md#orgplus-4-and-orgplus-5) | Reading the routine that writes it. |
| ❓ What Microsoft Organization Chart 1.0 keeps in an embedded object's `\x01Ole10Native` stream | [embedded charts](../format/embedding.md#microsoft-organization-chart-10) | A Word 6 or Office 4.x document holding a 1.0 chart. Org Plus for Windows 3.0, which serves 1.0's class, accepts either a length and an OPX chart or an object store, so it is one of those. |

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
| ❓ What `ReleaseCapture` returns during the print-time-code conversion on a real Windows 95, which decides whether such a chart opens | [`0x0FFC`](../format/records/0x0ffc-print-time-code.md) | Opening such a chart on Windows 95. Org Plus for Windows 3.0 has the same flaw, under Windows 3.1, whose `ReleaseCapture` returns nothing. |
| 🟡 Which face replaces a font that isn't installed | [text](../rendering/text.md#faces) | It depends on the machine's font list. |

## Layout and drawing

Every sample and the whole corpus match the C# layout. The only charts that don't are random charts with hidden boxes, 14 random styled trees from another seed, OrgPlus 4's `Acme Computers.opx`, even as the 1995 build saves it converted, 14 charts with deep columns beside a column below a silent position (all below), and ones the program draws from values it never sets: a text list's or stacked box with both template markers on one line ([text](../rendering/text.md#lines-outside-the-markers)), and an assistant style on an ordinary group ([layout styles](../format/layout-styles.md#an-assistant-style-on-an-ordinary-group)).

| Question | Where | What would settle it |
|---|---|---|
| ❓ Why OrgPlus 4's `Acme Computers.opx` still differs | [page](../rendering/page.md#centred) | As the 1995 build saves it converted, its boxes keep their sizes and heights, but the chart stands 14 further left on the page than the C# layout puts it, and the ten boxes of one subtree below a row of silent positions a further unit left. The program also fills a rectangle across the chart in its background colour, from 114 to 2330, which the C# layout doesn't draw. |
| ❓ Why 14 random styled trees outside the corpus differ | [columns](../rendering/columns.md) | The styled trees of `orgharness.goldens.random_trees(seed=77, styled=True)` match in 162 of 176 charts, with the same 14 differing before this round's changes: wide charts shifted as a whole (`r006`, 16 left) or with some groups moved (`r031`). Bisecting each to its smallest differing subtree would settle it. |
| ❓ How lines run past hidden boxes in each arrangement | [drawing](../rendering/drawing.md#hidden-boxes) | A hidden box isn't drawn and its lines meet its border's outside, but in 136 of 174 random styled trees with about a third of their boxes hidden the lines still differ: branches a unit off, and joining lines drawn in pieces round hidden boxes. The column routine has 16 hidden-box blocks (`0x41E25F` to `0x420B64`) and the row routine two (`0x424DF8`, `0x424E53`); reading them and measuring each style with hidden boxes would settle it. Hidden boxes come only from an `.ORG` import whose hidden-box pass stops, such as `Generated/Org/LostBranch`. |
| ❓ How a deep column packs against a column below a silent position | [rows](../rendering/rows.md#silent-positions) | A box's column whose subtree reaches toward the line of a silent position's column beside it stands a unit nearer that line than the C# layout puts it, in 11 of the charts built record by record (`sgap3`, `sgap6`, `sline3`); in three more (two silent positions, the first over a column of two whose first box has a column below) the whole chart stands a unit further right. Read how the column routine (`0x41D011`) merges a column's per-box reaches (`0x437340`). |

## Importing `.ORG`

The C# importer matches the 1995 build on every generated sample and on all 390 random charts the program imports (`OrgImportTests`), and on about 460 random trees with hidden boxes, assistants and orphans. No question about the import is open.

## The harness

From its own list of next steps:

1. control flow into callees, and floating point, in the taint trace;
2. CI for the harness tests;
3. a writer in C#, checked by having the program open what it writes and save it back unchanged.
