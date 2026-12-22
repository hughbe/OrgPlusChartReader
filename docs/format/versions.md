# Versions

The format has had several writers. This page says which are known, how to tell their files apart, and everything known to differ between them. Each record page has its own **Versions** section; this page gathers them.

## The writers

| Writer | What it is | How we know it | Writer id |
|---|---|---|---|
| **The 1995 build** | `ORGCHART.EXE` of Microsoft Organization Chart 2.0. Internal name `MSOCht32.EXE`, built 17 October 1995. Extracted from `Samples/msoc2.exe`. | Disassembled, and run in the harness. Wrote everything in `Samples/Generated`. | 4 |
| **The later build** | A later build of Microsoft Organization Chart. Which one isn't known. | Only from its files: the charts in `Samples`. | 4 |
| **Org Plus for Windows 3.0** | Banner Blue's `OPW.EXE`, "Version 3.00, December 16, 1994", from which Microsoft's edition was cut: its messages and dialogs are the same. | A 16-bit program. Its code is disassembled, and its resources and help read, by `orgharness.orgplus3`; the harness runs it with `windowsharness.win16` (`orgharness.opw`), which opens, saves and recalculates charts through its menus and dialogs. Its six sample files are in `Samples/OrgPlus3` and `Samples/OPS`. | 2 |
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
| the formulas' calculation order | [`0x1000`](records/0x1000-preserved.md) | skipped, and so lost on save |

"Honoured; no command" is why `Samples/Generated` holds charts with these features: a recipe adds the record by editing a chart, and the 1995 build then opens, draws and saves it.

### Opening a chart from another edition

When the [writer id](records/0x0002-0x0003-version.md) isn't 4, the program converts the chart to what Microsoft's edition supports and lists what it changed in a message box. Each line of that message names a feature of the format. The chart it then holds, and saves, is the converted one: the C# `OtherEditionConversion` makes the same file, and `Chart.From` lays out a chart from another edition from it ([library](../library.md)).

| Message | What is changed |
|---|---|
| Exclude hidden boxes | `0x0051` offset 6: hidden boxes are [taken out](#the-hidden-boxes) and their subordinates moved up |
| Change some of the chart styles | group styles outside Microsoft's eight ([the replacements](layout-styles.md#what-microsofts-edition-does-to-another-editions-styles)) |
| Change the size of some boxes | a box keeps a size of its own (`0x0054` offsets 6 and 8) or a sharing flag ([`0x0051`](records/0x0051-box.md) offsets 10 and 12) is clear. Every box gets the default size and both flags set. |
| Change the spacing between boxes | [`0x0020`](records/0x0020-page-info.md) offset 20 isn't 22, or a group's [spacing](#the-spacing) isn't the default |
| Remove field labels | text-style property `0x05` is cleared |
| Unwrap text in fields | text-style property `0x06` is cleared |
| Remove all text following a <return> from positions | a wrapping field is cut at its first carriage return, with the style runs past it |
| Exclude name-formatting of your fields | text-style property `0x08` |
| Exclude pictures in boxes | picture and amount field definitions |
| Exclude hidden branches | `0x0051` offset 8: the groups below are deleted |
| Exclude some of the fields in your chart | a box has text in a field that isn't one of the [four kept](#the-four-fields-kept) |
| Change the arrangement of fields in boxes | a template doesn't show the start of the new template 0: its fields, one to a line from the first marker, in the order kept |
| Remove lines inside boxes | templates with [`0x0023`](records/0x0023-box-template.md) opcodes `02` or `03` |
| Exclude some of your titles and footers | a title part other than 1 has text: it is emptied |
| Change the style of some of your text | font style bit 2 (underline) is cleared, in boxes, title part 1 and drawn text boxes |
| Change your amount fields to text fields | field kind 3 becomes 2. This one is done for every file, whatever its writer id. |
| Print time codes were encountered in your file, and their fields have been replaced by counts. | [`0x0FFC`](records/0x0ffc-print-time-code.md) head-count codes |

The message lists the lines in this order and ends "This may change the appearance of your chart."

Without a message, it also:

- sets the writer id to 4;
- clears the branch markers, page breaks and the flag after them ([`0x0FFD`](records/0x0ffd-global-info.md) offsets 2, 4 and 6) and sets the default styles (offsets 14 and 18) to 0 and 25;
- zeroes the title and footer side widths ([`0x0020`](records/0x0020-page-info.md) offsets 24 and 28) and sets offset 20 to 22;
- clears [`0x0022`](records/0x0022-page-setup.md) offset 8 (centre vertically) and sets offset 10 (centre horizontally). A chart that was centred vertically keeps its place: before converting, the program stores at offset 40 the anchor y that [centring gave it](../rendering/page.md#the-saved-anchor-y);
- turns fitting to pages off ([`0x009B`](records/0x009b-fit-to-pages.md) offset 2). The open has already fitted the chart, so it keeps the scale and the enlarged margins it fitted with, and lays the chart out at its own size between those margins ([the page](../rendering/page.md#a-chart-from-another-edition));
- replaces the templates with template 0 and one template for each set of the four fields that a box has text in (its id is that set, as bits in the order the fields were kept, or 1 for none), and gives each box the template of its set. Every template's insets are 8. The canvas's template is the top box's;
- keeps the field definitions of the four fields only, as text fields named Name, Title, Comment 1 and Comment 2 in the order kept, numbered in the order of their old numbers;
- [deletes and makes anew](#the-texts-made-anew) every field a box's own template doesn't place, and adds those a box lacks;
- leaves a silent position its size, gives it template 0 and no text.

#### What the open and save set

These happen to every chart the program opens and saves, whatever its writer id. A conversion of a chart from another edition has to do them too, to hold the file the program saves:

- every record the program [doesn't read](records/README.md#what-each-section-reader-handles) and doesn't write itself is lost: OrgPlus 4's backgrounds ([`0x00A1`–`0x00A4`, `0x4016`](records/0x4016-backgrounds.md)), the calculation orders ([`0x1000`, `0x2000`](records/0x1000-preserved.md)), formulas, links and the rest. The banner ([`0x0D0A`](records/0x0d0a-banner.md)) is the program's own;
- recalculation is saved off ([`0x0098`](records/0x0098-recalculation.md) 1);
- the chart frame's shadow summary is written from its shadow ([`0x0095`](records/0x0053-border.md#shadow-summary) offset 6), and every border's colour `HH` (offset 14) is 0;
- the last drawing object read, a shape or else a connector, is selected, and no other ([`0x0088`](records/0x0088-selected.md));
- the pages are settled, which keeps each drawing shape [inside the margins](../rendering/shapes.md#kept-on-the-page) and saves it moved.

**A chart with writer id 4 gets none of the conversion.** It keeps every feature it has, including ones Microsoft's edition couldn't have written. That is why a writer of our own should use 4 ([writing](../writing.md)), and why a chart marked 4 with a feature Microsoft's edition can't handle, such as text in the wrong title part, can hang the program.

#### The spacing

A group's spacing, as the conversion checks it, is offsets 10–16 of the `0x0054` of the last of its boxes that has one, or the canvas's when none has. When it isn't (22, 22, 22, 14) the group is reset to that, and its boxes lose their own `0x0054`. But the reset leaves the separate stacking gap of styles 5 and 6 (internal 13 and 14, [box layout](records/0x0054-box-layout.md)) at 0: each box laid out in one of them, by its group's style or for an assistant by the group's assistant style, then keeps a `0x0054` with the default size and spacing and offset 16 of 0. A group whose spacing is the default keeps its stacking gap of 14.

#### The texts made anew

A field made anew is empty, unwrapped and black 14 point Arial (Arial is added to the font table if it isn't there), with no label, name format or text shadow. Its alignment is 2 in a box laid out as a text list (style 5, once the styles are replaced; for an assistant, the group's assistant style), and 1 elsewhere. Its style records are written where they differ from the canvas's default text style; the wrapping and alignment always are.

#### The hidden boxes

The program takes the hidden boxes out as it does in a `.ORG` import ([hidden boxes](org.md#hidden-boxes)), from groups that are already split around their silent positions, and moves each group's line segments with its boxes ([moving lines](org.md#moving-lines)). A segment's records, its `0x0056` and `0x0094`, move together; a segment left in two places has a copy in each. Unlike an import, it takes them out of the top group too, last: a hidden top box's subordinates take its place among the top boxes, and if the top group is left with none, the group below takes its place. A co-manager group is an ordinary group here: when its first box goes, the boxes below it join the group above as ordinary boxes. A hidden manager's assistants join the assistants above it only once those have lost their own hidden boxes; when that leaves none, the hidden manager's assistants' group takes their group's place. Then:

- an assistant group left with no boxes but its silent position goes, and the group below that position hangs where the group hung;
- the boxes are numbered again, depth first, each group's silent position after its boxes, a co-manager group's too though it isn't written; each group's box count, assistant count, parent group and parent box follow, and the group ids stay. A group below a co-manager group names the group's first box as its parent;
- a group whose segments moved has as many as its boxes give it, 4*k* + ⌊*k*/2⌋ + 4, and none of them is selected: its `0x0088` records go, the stem's too;
- a connector follows its boxes to their new numbers; one to a box taken out goes, with the records after it;
- [`0x0020`](records/0x0020-page-info.md) offset 2 counts the boxes numbered, and [`0x0FFD`](records/0x0ffd-global-info.md) offset 24 the boxes still selected.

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

**OrgPlus 5** keeps the chart in a format of its own, compressed, in an [embedded document section](records/0x4023-embedded-document.md). The rest of the file is a preview for older programs: one box saying the chart needs OrgPlus 5, and a picture of the chart. The file starts with a [`0x0004`](records/0x0004-document-header.md) instead of a banner, writes 34 at `0x0FFD`, and from build 5.0.99 ends with a [note](records/0x0d0b-writer-note.md) after the root section. Microsoft's edition opens only the preview, and so does OrgPlus 4, which drops the document section ([reading it](records/0x4023-embedded-document.md#reading)). The chart is the document's [property stream](property-stream.md). When it saves a chart in OrgPlus 4's format instead, it adds the chart's [reports](records/0x4022-reports.md).

OrgPlus 5 also embeds its charts in Word, Excel and PowerPoint documents, as the file alone in the object's `CONTENTS` stream ([embedding](embedding.md)).

### What Org Plus for Windows 3.0 writes

Its writer is Microsoft's, with Org Plus's features left in. From its code:

- the [writer id](records/0x0002-0x0003-version.md) is always 2, with versions 1001 and 1010 dated 26 December 1992;
- the [password](records/0x0001-password.md) flag is always 0;
- it never writes [`0x0FFC`](records/0x0ffc-print-time-code.md);
- it writes [formulas](records/0x0013-formula.md) and evaluates them, and writes their [calculation order](records/0x1000-preserved.md) as record `0x1000`.

On opening a chart whose writer id isn't 4 it converts print time codes as Microsoft's edition does. 🟡 That is its only conversion: its open routine tests the writer id for nothing else.

### An older OPX format

A file with a [`0x0FFC`](records/0x0ffc-print-time-code.md) record in its global info section is read as an older form of OPX:

- an all-assistant group doesn't store its silent position, so the reader adds one;
- a connector's segment offsets of 0 are replaced by 10.

❓ Which Org Plus versions write this form. Org Plus for Windows 3.0 doesn't: it reads the record but has no code to write it.

### Imported pictures

Org Plus for Windows 3.0 stores a `.BMP` it imports as the 1995 build stores a pasted bitmap: `0x0085` chunks holding the file less its header, not the [`0x0081`, `0x0082`](records/0x0081-0x0082-bitmap.md) the 1995 build writes for a `.BMP`. It scales a large picture to fit 720 × 720 view units, where the 1995 build fits a paste in 720 × 576 ([pictures](pictures.md#versions)).

### Format version

[`0x0003`](records/0x0002-0x0003-version.md) holds the format version, 1001. The program refuses anything higher. No file with another value has been seen.

## Older formats

OPX isn't the only format the program opens. `OEMOpenChart` picks its reader by the file's **extension**:

| Extension | Reader | Covered here |
|---|---|---|
| `OPX`, `OPS` | the OPX reader | yes |
| `ORG` | the old Org Plus reader, for Org Plus 3.1, 4.0, 5.0 and 6.0 files | [the `.ORG` format](org.md) |
| `OPW` | none: the file is the program's object store, and is opened as the chart's store | [the `.OPW` format](opw.md) |
| `TXT`, `TAB` | the text importer | [text files](text.md) |

The program refuses Org Plus Advanced drawing board files (`.DWG`).

What little is known of the others:

**`.ORG`.** A list of NUL-terminated strings: `ORG`, the version (300, 400 or 499), 189 numbered header items and then the records, 39 strings to a box. [The `.ORG` format](org.md) has it all, and what the program makes of it.

**Text.** Each line, up to a carriage return, is a record. Commas separate the fields of a `.TXT` file, outside quotes, and tabs those of a `.TAB` file. The importer asks "Does each text record contain the name of its manager?" On Yes it shows a dialog ("Drag data up to match:") where the user drags columns up to make the employee's name and the manager's name. Each record then goes below the box whose employee's name is its manager's name. Without both, the boxes fill the chart a level at a time. [Text files](text.md) has it all, and what the program makes of it.

**`.OPW`.** The file of Org Plus for Windows before 3.0, which Org Plus for Windows 3.0 calls "OPW 1.0 format": the program's object store, written as it stands. Org Plus for Windows 3.0 opens `.OPW` and `.OPX` files from the same entry of its Open dialog, "Organization Chart (OPX) (*.OPX;*.OPW)", copies an `.OPW` file to its temporary file and uses it as the chart's store; it saves such a chart as OPX. OrgPlus 4's readme says an `.OPW` chart must be opened in Org Plus for Windows 2.0 or 3.0 and saved as `.OPX`. [The `.OPW` format](opw.md) has what is known; ❓ the objects inside, since no `.OPW` file has been seen.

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
- The conversion as a whole: every sample in `Samples` and `Samples/Generated` (785 charts) was marked with writer id 2 and opened and saved by the program, and the same bytes converted by `OtherEditionConversion` and then opened and saved by the program: the two saves are identical and the messages the same, but for field 0's kind, which the program sets to 1 whenever it opens a chart marked 4. So are Org Plus for Windows 3.0's four charts (`Samples/OrgPlus3`). Two samples, `Generated/Picture/PasteLarge` and `PasteScaled`, are refused whatever their writer id.
- The spacing: the check is at `0x49B1F1`, which compares the group's `+0x78`–`+0x84`, filled from the last box's `0x0054`, with the defaults at `0x52D08C`–`0x52D098` and on a difference calls `0x42A1AF`, which sets them and passes 0 for the separate stacking gap (`+0x88`). Measured on two-level trees with a `0x0054` on one or both children, in every style: only styles 5 and 6, or 7, 9, 18 and 19 replaced by them, save offset 16 as 0; a group whose spacing is the default keeps 14; a change to one group resets that group only. In a group of assistants with a silent position the last record is the silent position's (`test_another_editions_spacing_is_checked_per_group`).
- The fields made anew: `0x499E67`, called by the conversion at `0x49A969`, deletes from each box's text (`0x4D992F`) every field its template (`+0xBC`) doesn't place. In `Generated/Org/TextListBranch` the text list's boxes, with template 1, get Title, Comment 1 and Comment 2 aligned 2 whatever they held, and the other groups' boxes 1; changing a group's style to 5 (or 18) gives 2, to 0, 2, 3, 4 or 6, or only its assistant style to 5, gives 1 (`test_another_editions_new_texts_follow_the_text_list`).
- Fitting to pages: the conversion sets the document's `+0x2A` to 3 (`0x49A44D`), clearing flag 4 that `0x48C9D2` set from `0x009B`. A probe of the open of OrgPlus 4's `Acme Computers.opx` shows the open's two page passes fitted (pages 1989 by 2574, margins 111, 94, 99 and 99, scale 615), then after the conversion `0x41A77F` once more: the pagination across, then the title (`0x4D3558`), which paginates down and keeps the shapes on the page (`0x4D4060`), at the chart's own size (pages 2420 by 1584) between the same margins. `Edition/FitToPages` and `Edition/FitToPagesShape` hold the program's saves; `test_another_editions_fitted_chart_keeps_the_margins_and_scale_it_was_fitted_with`.
- What the open and save set: in the program's saves of samples changed by edits, the selection (`Edition/SelectedDrawing`, `test_the_open_selects_the_last_drawing_object`), the frame's shadow summary (sweeping `0x0096`'s type and offsets and `0x0095`'s stored summary, `test_the_chart_frames_shadow_summary_is_written_from_its_shadow`), the records it doesn't read and recalculation (`Edition/OrgPlus4Records`, `Edition/Recalculation`, `test_the_save_drops_the_records_the_program_doesnt_read`), and a border's `HH` (every save of `Generated/Draw/Rectangle.opx`, whose rectangle was drawn with 9, writes 0). `OtherEditionTests` checks the conversion of each sample, with the margins, scale and shapes the C# layout settles.
- The hidden boxes: the conversion at `0x49A311` runs the import's pass (`0x40D3EA`, `0x40C548`). The program's saves of 173 random trees with one to three hidden boxes (rows, deep branches, assistants, assistants below assistants, whole branches hidden), 192 with a hidden assistant and one or two hidden boxes below that have assistants of their own, 115 with co-managers, tagged line segments and connectors, and the samples `Generated/Edition` each match the conversion described here (`test_another_editions_hidden_boxes`, `test_another_editions_hidden_boxes_move_their_lines`, `test_another_editions_hidden_top_box_and_connectors`, `test_another_editions_hidden_boxes_counts_and_selections`, `test_another_editions_hidden_assistants_go_before_others_join_them`). A co-manager hidden in `Generated/Edition/HiddenCoManager` leaves one co-manager and a count of 3. In `Generated/Edition/HiddenAssistantsAbove` the top box's only assistant, A, is hidden, with B below its silent position and B's subordinate C, whose assistant is A2: A2's group, id 4, becomes the top box's assistants' group; with A shown, A2 joins A in group 1.
- The older readers are installed as a table of seven function pointers at `0x4BF56D`: `IOP*` routines for the old Org Plus formats and `IA*` routines for text. The `.ORG` reader's evidence is on [its page](org.md#evidence).
- The text importer's dialog is `PASTEDLG`, with a custom `OPWPASTELIST` control. Its evidence is on [its page](text.md#evidence). Fields no box fills are kept: `test_text_conversion_keeps_four_fields`.
- The help file, decompressed from `ORGCHART.HLP`, describes Microsoft's cut-down edition and lists what it drops from an Org Plus chart.
- Org Plus for Windows 3.0: the disc `ORGPLUS3` (`orgharness.orgplus3`, set `ORGPLUS3_ISO`) holds `OPW.EXE`, its help, `SAMPLES.LIB` (`SAMPLE2.OPX`, `SAMPLE3.OPX`), `TUTORIAL.LIB` (`TUTOR1.OPX`, `TUTOR2.OPX`) and `STYLES.LIB` (`3DGOLD.OPS`, `3DGRAY.OPS`). All six files have writer id 2, versions 1001 and 1010 with the same date as Microsoft's, the banner, and 4 at `0x0FFD` offset 0. Its readme says Microsoft Organization Chart 1.0 can open its charts. `OPW.EXE` has the password refusal, the print-time-code message and the "OPX opcodes" messages of the 1995 build word for word.
- Org Plus for Windows 3.0's version writer (`OPW.EXE` `9:5545`) writes `0x0003` with 1001 and `0x0002` with writer id 2 (`9:55B5`) and 1010, both dated 26/12/92. Its open routine sets the conversion flag `DS:0x0552` when the writer id isn't 4 (`12:097D`).
- OrgPlus 4 (`Opw32.exe` 4.1.127) and OrgPlus 5 (5.0.137) come from HumanConcepts' installers, `orgplus.exe` and `orgplus5.exe`, which `orgharness.orgplus45` checks by SHA-256 and unpacks into `Harness/.cache`. All 46 and 68 of their charts read with valid checksums and no record the C# reader doesn't know: `OrgPlus4_Charts_AreTheClassicFormat`, `OrgPlus5_Charts_HoldTheirDocument`. The page setup and palette lengths are from the same files.
