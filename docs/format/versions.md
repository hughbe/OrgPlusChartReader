# Versions

The format has had several writers. This page says which are known, how to tell their files apart, and everything known to differ between them. Each record page has its own **Versions** section; this page gathers them.

## The writers

| Writer | What it is | How we know it | Writer id |
|---|---|---|---|
| **The 1995 build** | `ORGCHART.EXE` of Microsoft Organization Chart 2.0. Internal name `MSOCht32.EXE`, built 17 October 1995. Extracted from `Samples/msoc2.exe`. | Disassembled, and run in the harness. Wrote everything in `Samples/Generated`. | 4 |
| **The later build** | A later build of Microsoft Organization Chart. Which one isn't known. | Only from its files: the charts in `Samples`. | 4 |
| **Org Plus for Windows 3.0** | Banner Blue's `OPW.EXE`, "Version 3.00, December 16, 1994", from which Microsoft's edition was cut: its messages and dialogs are the same. | A 16-bit program, so the harness can't run it. Its resources and help are read by `orgharness.orgplus3`, and its six sample files are in `Samples/OrgPlus3` and `Samples/OPS`. | 2 |
| **Other Org Plus editions** | Earlier Org Plus for Windows, and Org Plus Advanced (for DOS). | From the Org Plus code the 1995 build still carries, and the messages it shows when it converts a chart. | not 4 |
| **OrgPlus 4** | HumanConcepts' successor (2002), `Opw32.exe` 4.1 build 127. Writes this format, with records of its own. | Its installer, unpacked by `orgharness.orgplus45`: its 46 sample charts and styles, and its code, disassembled. | 2 |
| **OrgPlus 5** | HumanConcepts' next program (2004), `OrgPlus5.exe` and `HCOpx5.dll` 5.0.137. Keeps a chart in a format of its own, inside a file of this one beside a preview. | Its installer: its 68 sample charts and templates, from builds 5.0.99–5.0.127 and earlier, and its code. | 2 |

**`TEMPLATE.MSO`** ships with the 1995 build and is the chart new charts start from. It has the banner and 4 at `0x0FFD` offset 0, like the 1995 build's own files.

**The 1995 build is the only ground truth.** Every statement in these pages about what "the program" does was read from its code or measured by running it. What the later build and Org Plus do is inferred.

## Telling files apart

| Check | 1995 build | Later build | Org Plus |
|---|---|---|---|
| [`0x0002`](records/0x0002-0x0003-version.md) offset 2, the writer id | 4 | 4 | 2 in the files of Org Plus for Windows 3.0, OrgPlus 4 and OrgPlus 5 |
| [`0x0D0A`](records/0x0d0a-banner.md) banner | present | absent | present in Org Plus for Windows 3.0's and OrgPlus 4's (HumanConcepts'), absent from OrgPlus 5's |
| [`0x0004`](records/0x0004-document-header.md), first | absent | absent | OrgPlus 5's only |
| [`0x0FFD`](records/0x0ffd-global-info.md) offset 0 | 4 | 8 | 4 in Org Plus for Windows 3.0's and OrgPlus 4's, 34 in OrgPlus 5's |
| [`0x0089`](records/0x0089-dev-mode.md) DevMode | always | only when a printer has been set up | |

The file extension matters too: the program picks its reader by it ([older formats](#older-formats)).

## The 1995 build and the later build

Only three differences are known, and none matters to the 1995 build when it opens a file:

| | 1995 build | Later build |
|---|---|---|
| banner `0x0D0A` | always written | never written |
| `0x0FFD` offset 0 | 4 | 8 |
| `0x0089` DevMode | always written | written only when a printer has been set up |

Everything else in the later build's files matches what the 1995 code writes.

❓ Whether the later build reads, lays out or draws anything differently. Nothing suggests it does, but it has never been run. Its files show text boxes with stepped shadow types, so its menus may offer more than the 1995 build's.

One more variation isn't a difference between builds. [`0x009C` FontInfo](records/0x0025-0x009c-fonts.md) is written only when the program runs on Windows 95 or NT 4.0 or later.

## Microsoft's edition and Org Plus

Microsoft's edition is Org Plus with features removed. The file format is Org Plus's, so a file can describe things Microsoft's edition has no command for.

### Features only Org Plus has

| Feature | In the file | In Microsoft's edition |
|---|---|---|
| more than four fields | [field definitions](records/0x0010-0x0012-field-definitions.md) | [four are kept](#the-four-fields-kept) |
| amount (numeric) fields | field kind 3; [`0x0071`](records/0x0071-number-format.md), [`0x0070`](records/0x0070-numeric-value.md), [`0x0099`](records/0x0099-field-flags.md) | turned into text fields; the records are never read |
| formulas | [`0x0013`](records/0x0013-formula.md), [`0x0098`](records/0x0098-recalculation.md) | never read; the evaluator is disabled |
| excluding a box from calculations | [`0x009A`](records/0x009a-exclude-from-calculations.md) | read and written, with no effect |
| head-count codes | [`0x0FFC`](records/0x0ffc-print-time-code.md) | converted, but the counts never appear |
| picture fields, pictures in boxes | field kind 4; [`0x0087`](records/0x0087-picture-box.md) | a box picture in its own chart is drawn; another edition's are dropped |
| the other layout styles | [layout styles](layout-styles.md) | laid out in its own chart; replaced in another edition's |
| stem positions | [`0x0042`](records/0x0042-group-layout.md) offset 16 | honoured; no command |
| hidden boxes and branches | [`0x0051`](records/0x0051-box.md) offsets 6, 8 | kept in its own chart; another edition's are removed |
| box sizes that aren't shared | `0x0051` offsets 10, 12 | honoured; no command |
| box spacing | [`0x0054`](records/0x0054-box-layout.md) | honoured; no command |
| rounded and octagonal boxes | [`0x0053`](records/0x0053-border.md) offset 4 | drawn; no command |
| shadow types 5–9 | [`0x0092`](records/0x0092-shadow.md) | drawn; not on the menu |
| the chart frame | `0x0095`, `0x0096` | drawn; no command |
| arrowheads | [`0x0094`](records/0x0094-arrow.md) | drawn and kept; no command |
| anchored shapes | [`0x0097`](records/0x0097-anchor.md) | honoured and kept; no command |
| lines inside boxes, hidden fields, several fields on a line | [`0x0023`](records/0x0023-box-template.md) opcodes | drawn; no command |
| field labels, wrapping, underline | [text-style](records/0x0061-text-style.md) properties `0x05`, `0x06`, `0x01` | honoured; no command |
| name formats per field | text-style property `0x08` | one format for the whole chart |
| all six title parts | [`0x0026`](records/0x0026-title-part-index.md) | only part 1; text in the others can hang the program |
| passwords | [`0x0001`](records/0x0001-password.md) | the file is refused |
| layout directions other than top to bottom | [`0x0022`](records/0x0022-page-setup.md) offset 2 | the file is refused |
| preserved records | [`0x1000`](records/0x1000-preserved.md) | skipped, and so lost on save |

"Honoured; no command" is why `Samples/Generated` holds charts with these features: a recipe adds the record by editing a chart, and the 1995 build then opens, draws and saves it.

### Opening a chart from another edition

When the [writer id](records/0x0002-0x0003-version.md) isn't 4, the program converts the chart to what Microsoft's edition supports and lists what it changed in a message box. Each line of that message names a feature of the format.

| Message | What is changed |
|---|---|
| Change some of the chart styles | group styles outside Microsoft's eight ([the replacements](layout-styles.md#what-microsofts-edition-does-to-another-editions-styles)) |
| Change the spacing between boxes | [`0x0020`](records/0x0020-page-info.md) offset 20 and the [`0x0054`](records/0x0054-box-layout.md) spacing values are reset: every group gets a new chart's |
| Change the size of some boxes | box width and height (`0x0054` offsets 6 and 8); the sharing flags ([`0x0051`](records/0x0051-box.md) offsets 10 and 12) are set |
| Exclude hidden boxes | `0x0051` offset 6 |
| Exclude hidden branches | `0x0051` offset 8: the groups below are deleted |
| Remove field labels | text-style property `0x05` is cleared |
| Unwrap text in fields | text-style property `0x06` is cleared |
| Remove all text following a <return> from positions | a wrapping field is cut at its first carriage return |
| Exclude name-formatting of your fields | text-style property `0x08` |
| Exclude pictures in boxes | picture and amount field definitions |
| Change your amount fields to text fields | field kind 3 becomes 2. This one is done for every file, whatever its writer id. |
| Exclude some of the fields in your chart | only [four fields](#the-four-fields-kept) are kept |
| Change the arrangement of fields in boxes | every box gets template 0 |
| Remove lines inside boxes | templates with [`0x0023`](records/0x0023-box-template.md) opcodes `02` or `03` |
| Exclude some of your titles and footers | title parts other than 1 are emptied |
| Change the style of some of your text | font style bit 2 (underline) is cleared |
| Print time codes were encountered in your file, and their fields have been replaced by counts. | [`0x0FFC`](records/0x0ffc-print-time-code.md) head-count codes |

Without a message, it also:

- sets every template's four insets to 8, keeping its fields;
- clears [`0x0022`](records/0x0022-page-setup.md) offset 8 (centre vertically) and sets offset 10 (centre horizontally);
- zeroes the two guide insets ([`0x0020`](records/0x0020-page-info.md) offsets 24 and 28);
- sets the default styles ([`0x0FFD`](records/0x0ffd-global-info.md) offsets 14 and 18) to 0 and 25.

**A chart with writer id 4 gets none of this.** It keeps every feature it has, including ones Microsoft's edition couldn't have written. That is why a writer of our own should use 4 ([writing](../writing.md)), and why a chart marked 4 with a feature Microsoft's edition can't handle, such as text in the wrong title part, can hang the program.

#### The four fields kept

The conversion keeps at most four fields and no picture fields. It takes them in this order, passing over fields it already has and any field not defined as a text field, until it has four:

1. the fields on the lines between the markers of the top box's template, in order;
2. the fields between the markers of each template in turn, starting with template 0;
3. the fields on any line of each template in turn.

With fewer than four it adds new fields, numbered with the lowest numbers not taken. A field counts whether or not any box fills it. The `.ORG` importer deletes the fields no record fills before this, but the text importer doesn't ([text](text.md#the-fields)). The fields keep their places in the list of [field definitions](records/0x0010-0x0012-field-definitions.md), by number, but are renamed Name, Title, Comment 1 and Comment 2 in the order they were taken, and template 0 shows them in that order. In a `.ORG` import a box keeps the text only of the fields its own template showed ([importing](org.md#importing)).

### OrgPlus 4 and OrgPlus 5

**OrgPlus 4** writes the classic format: writer id 2, the same versions and dates, a banner of its own and 4 at `0x0FFD`. It adds:

| Feature | Records |
|---|---|
| backgrounds: gradients, textures and pictures behind boxes, shapes and the chart | [`0x4016`, `0x4020`, `0x00A1`–`0x00A4`](records/0x4016-backgrounds.md) |
| link fields | field kind 6, [`0x009D`, `0x009E`](records/0x009d-0x009e-link.md) |
| preserved records, 32-bit | [`0x2000`–`0x23E7`](records/0x1000-preserved.md) |
| groups made only of silent positions, with silent positions allowed anywhere | [`0x0041`](records/0x0041-group.md) offset 14 set; the 1995 build stands them in the row as boxes of no size ([silent positions](../rendering/rows.md#silent-positions)) |

Its [`0x0022`](records/0x0022-page-setup.md) is 81, 83 or 94 bytes long and its [`0x0090`](records/0x0090-color-palette.md) 32. The 1995 build opens its charts as another edition's, skipping these records: a link field becomes a text field and a background is lost.

**OrgPlus 5** keeps the chart in a format of its own, compressed, in an [embedded document section](records/0x4023-embedded-document.md). The rest of the file is a preview for older programs: one box saying the chart needs OrgPlus 5, and a picture of the chart. The file starts with a [`0x0004`](records/0x0004-document-header.md) instead of a banner, writes 34 at `0x0FFD`, and from build 5.0.99 ends with a [note](records/0x0d0b-writer-note.md) after the root section. Microsoft's edition opens only the preview, and so does OrgPlus 4, which drops the document section ([reading it](records/0x4023-embedded-document.md#reading)). ❓ The document's property stream isn't decoded.

OrgPlus 5 also embeds its charts in Word, Excel and PowerPoint documents, as the file alone in the object's `CONTENTS` stream ([embedding](embedding.md)).

### An older OPX format

A file with a [`0x0FFC`](records/0x0ffc-print-time-code.md) record in its global info section is read as an older form of OPX:

- an all-assistant group doesn't store its silent position, so the reader adds one;
- a connector's segment offsets of 0 are replaced by 10.

❓ Which Org Plus versions write this form. Org Plus for Windows 3.0 doesn't: none of its files has the record.

### Format version

[`0x0003`](records/0x0002-0x0003-version.md) holds the format version, 1001. The program refuses anything higher. No file with another value has been seen.

## Older formats

OPX isn't the only format the program opens. `OEMOpenChart` picks its reader by the file's **extension**:

| Extension | Reader | Covered here |
|---|---|---|
| `OPX`, `OPS` | the OPX reader | yes |
| `ORG` | the old Org Plus reader, for Org Plus 3.1, 4.0, 5.0 and 6.0 files | [the `.ORG` format](org.md) |
| `OPW` | an Org Plus for Windows reader | no |
| `TXT`, `TAB` | the text importer | [text files](text.md) |

The program refuses Org Plus Advanced drawing board files (`.DWG`).

What little is known of the others:

**`.ORG`.** A list of NUL-terminated strings: `ORG`, the version (300, 400 or 499), 189 numbered header items and then the records, 39 strings to a box. [The `.ORG` format](org.md) has it all, and what the program makes of it.

**Text.** Each line, up to a carriage return, is a record. Commas separate the fields of a `.TXT` file, outside quotes, and tabs those of a `.TAB` file. The importer asks "Does each text record contain the name of its manager?" On Yes it shows a dialog ("Drag data up to match:") where the user drags columns up to make the employee's name and the manager's name. Each record then goes below the box whose employee's name is its manager's name. Without both, the boxes fill the chart a level at a time. [Text files](text.md) has it all, and what the program makes of it.

**`.OPW`.** The extension of Org Plus for Windows before 3.0. Org Plus for Windows 3.0 opens `.OPW` and `.OPX` files from the same entry of its Open dialog, "Organization Chart (OPX) (*.OPX;*.OPW)", and OrgPlus 4's readme says an `.OPW` chart must be opened in Org Plus for Windows 2.0 or 3.0 and saved as `.OPX`. ❓ The format itself: no `.OPW` file has been seen.

## Analysing another version

When a new build, edition or file turns up, these are the things to find out and write down. The aim is that each row of the tables above gains a column.

1. **Identify it.** The writer id, the `0x0003` and `0x0002` versions and dates, whether it has a banner, `0x0FFD` offset 0. For a program: its file name, internal name, build date and exports.
2. **Diff its files against a known writer's.** Parse a file into records and compare with a 1995-build file of the same chart: records only one has, lengths that differ, values outside the documented ranges. `python -m orgharness.diff` does this record by record.
3. **Look for records and values this documentation calls program only, read only or Org Plus only.** A file from Org Plus should have some of them, and each one seen settles a 🟡 or ❓.
4. **Open its files in the 1995 build** in the harness. The conversion messages say which features it found.
5. **If the program itself is available,** find its record writer and reader, as [reverse engineering](../reverse-engineering/README.md) describes for the 1995 build, and compare the list of record ids each handles with [the index](records/README.md).
6. **Record it.** Add the writer to the tables on this page, and add or extend the **Versions** section of each record page it touches. Say which writer every new statement is about.

The questions a new version would most likely answer are listed in [open questions](../reverse-engineering/open-questions.md).

## Evidence

- The conversion routine is at `0x49A311`. It builds its message from string resources `0x2CEC`–`0x2CFC`; pairing each string with the condition that selects it named several fields.
- The four fields are picked by `0x4997F1`: `0x499657` runs over a template's lines (from the first marker's to the second's when its last argument is set, else all) and appends each field not yet picked, while fewer than four, that `0x49A861` passes: defined and of kind 0, so not a picture (`0x4995FD` tests the list); it is called for the first box's template (`+0xBC`), then for every template with the markers, then without. `0x49A311` then deletes the fields not picked (`0x49AEA2`). Measured on `.ORG` imports ([evidence](org.md#evidence)), where the top box's fields come first and the rest follow template 0.
- The older readers are installed as a table of seven function pointers at `0x4BF56D`: `IOP*` routines for the old Org Plus formats and `IA*` routines for text. The `.ORG` reader's evidence is on [its page](org.md#evidence).
- The text importer's dialog is `PASTEDLG`, with a custom `OPWPASTELIST` control. Its evidence is on [its page](text.md#evidence). Fields no box fills are kept: `test_text_conversion_keeps_four_fields`.
- The help file, decompressed from `ORGCHART.HLP`, describes Microsoft's cut-down edition and lists what it drops from an Org Plus chart.
- Org Plus for Windows 3.0: the disc `ORGPLUS3` (`orgharness.orgplus3`, set `ORGPLUS3_ISO`) holds `OPW.EXE`, its help, `SAMPLES.LIB` (`SAMPLE2.OPX`, `SAMPLE3.OPX`), `TUTORIAL.LIB` (`TUTOR1.OPX`, `TUTOR2.OPX`) and `STYLES.LIB` (`3DGOLD.OPS`, `3DGRAY.OPS`). All six files have writer id 2, versions 1001 and 1010 with the same date as Microsoft's, the banner, and 4 at `0x0FFD` offset 0. Its readme says Microsoft Organization Chart 1.0 can open its charts. `OPW.EXE` has the password refusal, the print-time-code message and the "OPX opcodes" messages of the 1995 build word for word.
- OrgPlus 4 (`Opw32.exe` 4.1.127) and OrgPlus 5 (5.0.137) come from HumanConcepts' installers, `orgplus.exe` and `orgplus5.exe`, which `orgharness.orgplus45` checks by SHA-256 and unpacks into `Harness/.cache`. All 46 and 68 of their charts read with valid checksums and no record the C# reader doesn't know: `OrgPlus4_Charts_AreTheClassicFormat`, `OrgPlus5_Charts_HoldTheirDocument`. The page setup and palette lengths are from the same files.
