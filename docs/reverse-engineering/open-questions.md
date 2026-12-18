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
| [`0x0FFD`](../format/records/0x0ffd-global-info.md) offset 6 | a document flag. Read only by property `0x74`, which nothing asks for. |

The harness's taint trace agrees: all four are saved but not used.

## Needs Windows

| Question | Where | What would settle it |
|---|---|---|
| 🟡 Whether the rasteriser's pixels are Windows's | [rasterising](../rendering/rasterising.md) | Playing the program's recorded GDI calls through real GDI to make bitmap goldens. |
| ❓ What `ReleaseCapture` returns during the print-time-code conversion on a real Windows 95, which decides whether such a chart opens | [`0x0FFC`](../format/records/0x0ffc-print-time-code.md) | Opening such a chart on Windows 95. Org Plus for Windows 3.0 has the same flaw, under Windows 3.1, whose `ReleaseCapture` returns nothing. |

## Layout and drawing

Every sample and the whole corpus match the C# layout, and so do the random trees built to test it: the styled trees of `orgharness.goldens.random_trees(seed=77, styled=True)`, trees mixing the Org Plus styles under borders 0, 1, 10, 12, 14 and 22, deep columns beside silent positions, and chained styles on ordinary groups. The charts that don't match are of three kinds. A text list or stacked box in style 6, 7, 9 or 19 with both template markers on one line is drawn from stack values the program never sets ([text](../rendering/text.md#lines-outside-the-markers)). The C# renderer doesn't draw pictures, so a picture shape is missing from its drawing. And OrgPlus 4's `Acme Computers.opx` is converted differently, below; as the 1995 build saves it converted, it matches but for its picture shape.

| Question | Where | What would settle it |
|---|---|---|
| ❓ What the conversion does to OrgPlus 4's `Acme Computers.opx` that `OtherEditionConversion` doesn't | [versions](../format/versions.md#opening-a-chart-from-another-edition) | The chart is fitted to one page. The conversion (`0x49A311`) sets the document's `+0x2A` to 3, which turns fitting off, after the open has fitted the chart: the program saves the fitted scale, 615, and the margins enlarged by 812/615 (84 to 111), and lays the chart out at full size between them, so it stands 70 right of where the C# layout puts it. The program's save also moves the drawing shape 9 up (top 303 to 294), clears the chart frame's bottom shadow (`ShadowEdges` 152 to 72), sets the recalculation off, and drops OrgPlus 4's background records and calculation order. Reading where `0x49A311` and the save make each change, and a generated sample for each, would settle it. |

## Importing `.ORG`

The C# importer matches the 1995 build on every generated sample and on all 390 random charts the program imports (`OrgImportTests`), and on about 460 random trees with hidden boxes, assistants and orphans. No question about the import is open.

## The harness

From its own list of next steps:

1. control flow into callees, and floating point, in the taint trace;
2. CI for the harness tests;
3. a writer in C#, checked by having the program open what it writes and save it back unchanged.
