# The `.ORG` format

Org Plus's older chart format, for Org Plus 3.1 to 6.0, which Microsoft Organization Chart imports when a file's extension is `ORG` ([older formats](versions.md#older-formats)). Everything here is about what the 1995 build's reader takes from a file. No file written by Org Plus has been seen: the samples in `Samples/Generated/Org` were built by `orgharness.orgfile` and imported by the program, which saved each beside it as `.opx`.

| | |
|---|---|
| Signature | `ORG`, in any case |
| Versions | 300, 400, 499 |
| Text | the OEM code page (437) |
| C# | `OrgPlusChart`, `OrgPlusRecord` |
| Samples | `Samples/Generated/Org/*.org`, with the chart the program made of each |

## Layout

A file is a list of **strings**, each ended by a NUL. There are no lengths and no binary fields: numbers are written as decimal text. The strings are numbered as the program counts them, from 1:

| Strings | What |
|---|---|
| 1 | `ORG` |
| 2 | the version: `300`, `400` or `499` |
| 3 to `0xBF` | the [header items](#the-header-items), one string each. Version 300 has fewer: [versions](#versions). |
| then | any number of further strings, skipped, up to an empty one |
| then | the [records](#records), 39 strings each, one record per box |

```
4F 52 47 00  34 30 30 00              "ORG", "400"
00 00 00 00 00 00 31 00 31 00 31 00   items 3-8 ("" ... "1" ...)
...                                   items up to 0xBF
00                                    the empty string that ends the header
31 00 00 00 ... 41 6E 6E 00 ...       record 1: "1", "", "", ... "Ann", ...
```

A record starts at every 39th string after the header that isn't at the end of the file, so a short last record reads as if its missing fields were empty. A file with no records is refused: "Unable to open file. It has no data records."

## The header

The reader takes the first 8 bytes as the header and splits them into the signature and the version. `ORG` is compared without regard to case. The version must be one of `300`, `400` and `499`; anything else, `299`, `401` or `abc` say, is refused with "Invalid file format. MS Organization Chart can only open files from Org Plus versions 3.0 and above." So is a file that doesn't start with `ORG`.

## The header items

An item is read as a number with C's `atoi` (leading white space, a sign, digits up to the first other character; 0 if there are none) unless the table says it is text. An empty item is 0.

**Fields shown.** Each box's text sits in **fields** 0 to 17 ([records](#records) says which text fills which field). The program makes three sets of box templates from these items, and [each box uses one](#templates):

| Item | Meaning |
|---|---|
| `0x07`, `0x08`, `0x09`, `0x12`, `0x13`, `0x14` | Not 0: the **ordinary** templates show field 0, 1, 2, 3, 4 or 5, one line each. |
| `0x15`–`0x1A` | Not 0: the **grouped** templates, for boxes in a column, pairs or fours group, show field 0–5. |
| `0x1B`–`0x20` | Not 0: the **assistant** templates show field 0–5. |
| `0x29` | Not 0: every template shows fields 6 and 7 on a first line and 8 and 9 on a last line, after the box's other lines. |
| `0x2A`, `0x2B` | Not 0: every template shows field 10, or field 11, on a line after fields 0–5. |
| `0x2C` | Not 0: the name, field 0, comes after the other text lines instead of first: fields 1–5, 10 and 11, then field 0. |

**Amounts.** A record has six amounts, which fill fields 12 to 17.

| Item | Meaning |
|---|---|
| `0x41`–`0x46` | Amount 0–5: 0 not shown, 2 consolidated and not shown, 3 consolidated and shown, any other value shown. The program can't import a consolidated amount: it says "MS Organization Chart will not import the consolidated amounts in your chart." |
| `0x35`–`0x3A` | Not 0: amount 0–5 has a currency sign, `$1234568`. |
| `0x3B`–`0x40` | Amount 0–5's decimal places. The amount is rounded: `1234567.891` with 2 is `1234567.89`, with 0 `1234568`. |
| `0x4B` | Not 0: every amount has thousands separators, `1,234,568`. |
| `0x47` | Not 0: every amount shows its field's label ([text-style](records/0x0061-text-style.md) property 5). |
| `0x48` | Not 0: the amounts are right-aligned. 0: they are aligned as the text is (item `0x28`). |
| `0x75`–`0x7A` | The boxes that leave amount 0–5 out though the chart shows it: 1 the top box, 2 the boxes at the chart's lowest level and every assistant, any other value none. |
| `0x2E` | 0: the chart's consolidated amounts need recalculating. The program asks "Consolidated amounts need to be recalculated…"; answering No stops the import. |

**Styles and layout.**

| Item | Meaning |
|---|---|
| `0x22` | The box style of every box whose record doesn't give one: a [box style code](#box-styles). |
| `0x0F` | The style of the lowest levels of boxes: a [group style code](#group-styles). Codes 16 and up crash the 1995 build. |
| `0x74` | Not 0: overrides item `0x0F`. |
| `0x70` | The [font styles](#font-styles) of the name, the title and the other fields, as three digits. |
| `0x28` | The text's alignment ([text-style](records/0x0061-text-style.md) property 7): 0 left, 2 right, any other value centred. |
| `0x49` | Not 0: every text line shows its field's label (text-style property 5). |
| `0x0C` | Not 0: every gap between boxes is halved (the [`0x0054`](records/0x0054-box-layout.md) gaps 22, 22, 22 and 14 become 11, 11, 11 and 7). |
| `0x0E` | Not 0: a printer edge allowance of 36 ([`0x0022`](records/0x0022-page-setup.md) offset 28). |
| `0x6C` | The paper size, 0 to 8: Letter, Legal, A4, B5, 14 × 11 in, 11 × 17 in, 17 × 22 in, 22 × 34 in and 34 × 44 in. |
| `0x6B` | The orientation: 2 portrait, any other value landscape. |

The reader puts the paper size and orientation into the chart's printer settings, but the program sets those back to landscape Letter before the import ends, so neither reaches the chart it saves (which keeps paper size 1).

**Text.**

| Item | Meaning |
|---|---|
| `0x7B`–`0x7D` | Text: the chart title's three lines. |
| `0x4C` | The title's font: 1 bold, 2 bold at 18 points, any other value the plain 14 points. |
| `0x55` | Version 499 only: the [name format](name-formats.md) of field 0, when field 0 is named `Name` (in any case, brackets taken off). 0 for none. The conversion after the import drops it. |
| `0x7F`–`0x8E` | Text: four lines each for the title's other parts, 0, 2, 3 and 5. Text in any of them sends the 1995 build into an endless loop as it wraps it, as text in those parts of an OPX title does. |
| `0xB4`–`0xBF`, `0xA1`–`0xA6` | Text: the [names](#field-names) of fields 0–11 and 12–17. |

**Items with no effect.** Items 3, 5, 6, `0x0A`, `0x0D`, `0x11`, `0x21`, `0x23`–`0x26`, `0x2D`, `0x2F`–`0x34`, `0x4A`, `0x4D`–`0x54`, `0x56`–`0x68`, `0x6A`, `0x6D`–`0x6F`, `0x71`–`0x73`, `0x7E`, `0x8F`–`0xA0` and `0xA7`–`0xB3` are read and ignored. Items 4 and `0x0B` are stored and never used, and items `0x10` and `0x27` set flags the reader sets again for every record.

### Field names

A name is up to 10 characters with any `<` and `>` taken out, so `<Name>` is `Name`. A field without a name that has text gets "Untitled" and the character `0x30 + k`, where k counts the nameless fields from field 0: the first is "Untitled1", the tenth "Untitled:".

### Group styles

Item `0x0F` (or `0x74`) and record field 12 hold a **group style code**:

| Code | Group style | [Layout style](layout-styles.md) |
|---|---|---|
| 0 | none set: the default row | 0 |
| 1 | staggered row | 1 |
| 2 | text list | 5 |
| 3 | stack | 6 |
| 4 | column | 2 |
| 5 | pairs | 3 |
| 6 | fours | 4 |

Item `0x0F` styles the **lowest level** of boxes, the groups at the chart's greatest depth. Codes 7 to 13 style the two lowest levels at once:

| Code | Level above the lowest | Lowest level |
|---|---|---|
| 7 | column | column |
| 8 | column | text list |
| 9 | column | stack |
| 10 | pairs | column |
| 11 | pairs | text list |
| 12 | pairs | stack |
| 13 | fours | column |

Codes 14 and 15 style the three lowest levels: 14 a column, a column and then a stack at the lowest; 15 pairs, a column and a stack. Codes 16 and up crash the 1995 build.

### Box styles

Item `0x22` and record field 7 hold a **box style code**, which becomes the box's [border](records/0x0053-border.md) and [shadow](records/0x0092-shadow.md):

| Code | Box |
|---|---|
| 0, 1 and any other | a single solid border |
| 2 | a dashed border |
| 3, 4 | a double border (`0x1F`) |
| 5 | a block shadow, offset 4 |
| 6 | a drop shadow, offset 4 |
| 7 | no border |

The dashed line is a setting of the reader's that only the box styles with a border set: code 2 sets it, the others but 7 clear it. So a box with no border (its own code 7, or item `0x22`'s when that is 7) has a dashed border line when the record before it, in the file, had one.

### Font styles

Item `0x70` is read as a number and split into hundreds, tens and units. The hundreds digit styles every box's field 0 (the name), the tens digit field 1 (the title) and the units digit every other field: 1 bold, 2 underline, 3 italic, 0 normal. So `132` makes names bold, titles italic and the rest underlined.

## Records

Fields are numbered from 1. All but the text lines and amounts are numbers, read with `atoi`.

| Field | Meaning |
|---|---|
| 1 | **Id**. Other records name the box by it. |
| 2 | **Manager id**: the id of the box's manager. Ids are compared as the numbers they read as, and when two records share an id the first is the manager. The first box whose manager no record has is the **top box**, and every box with the same manager id is in its group. Any other box whose manager no record has is an **orphan** ([the tree](#the-tree)). |
| 3, 4, 14 | Read and never used. |
| 5 | **Kind**: 0 an ordinary box, 1 a hidden box, 2 an assistant. |
| 6 | **The box's drop**, the line from the joining line down to it: 1 the group's line, 2 dotted, 0 or any other value no line. The program saves 0 as a [segment](structure.md#the-lines-section) of line style 0 and 2 as one of style 3 (dotted); for 1 it writes no segment. |
| 7, 8 | **Box style**: field 8 not 0 gives the box field 7's [box style](#box-styles) instead of item `0x22`'s. A box with no border keeps the border line, dashed or solid, of the record before it. |
| 9 | Not 0: the box shows no text lines, only its amounts. Assistants ignore it. |
| 10, 11, 15, 16 | Not read. |
| 12, 13 | **Subordinate style**: field 13 not 0 gives the group of the box's subordinates field 12's [group style](#group-styles). Codes above 6 set nothing. |
| 17 | Not 0: the box shows no amounts, unless it is the top box or at the chart's lowest level. With field 9 the box shows nothing. |
| 18–21 | Not read. |
| 22–33 | **Text lines** 0 to 11. |
| 34–39 | **Amounts** 0 to 5, as text: `12.5`. Formatted by the [amount items](#the-header-items). |

### Templates

Each box uses one template, chosen in this order:

1. An **assistant** (field 5 = 2) uses the assistant templates.
2. A box with **field 9** set uses a template of its amounts alone (nothing, with field 17).
3. The **top box**, the record with id 1, uses the ordinary templates.
4. A box in a **column, pairs or fours** group uses the grouped templates.
5. A box in a **text list or stack** group, and every box below it, shows field 0 alone and no amounts.
6. Any other box uses the ordinary templates.

Each template shows the chart's amounts (items `0x41`–`0x46`) after its text lines, less those items `0x75`–`0x7A` leave out at the box's level, and none when field 17 says so. Items `0x29`, `0x2A`, `0x2B` and `0x2C` place fields in every template.

### Text lines

The twelve lines fill fields in pairs: line 2i fills field i and line 2i + 1 fills field 6 + i, so lines 0, 2, 4 and 6 are fields 0–3 (the Name, Title, Comment 1 and Comment 2 the conversion names them) and the odd lines fields 6–11. Amount i fills field 12 + i.

Before that the reader changes some lines:

- **A line ending in `[`** has the next line copied over the `[`, so `Ann[` followed by `Lee` is `AnnLee`. The next line keeps its own text too. Line 11's next is amount 0. The copy's NUL is written one byte past the end, so the line keeps whatever byte came after its own NUL: an empty next line leaves `T[` as it was.
- **A line starting with `@`, `^`, `]`, `>` or `)`**, or with `#` followed by nothing, `:`, `S` or `s`, is a **marker line**, and the reader marks the chart as having them. A `#` marker line is emptied; so is a `)` line unless the line before was a `)` line too. The other marker lines keep their text, which the program then treats as markers: in the samples `@at` showed as ` at`, `^c` as nothing, and a `]` line's field disappeared.
- The reader tests whether line 0 starts with byte `0xED`, to empty all twelve lines, but compares the byte sign-extended, so the test never matches and `0xED` lines are kept.

Text is in the OEM code page: the program converts it with `OemToCharA`, so `82` is é and `9C` is £.

## Importing

What the 1995 build makes of a file:

- **The tree** comes from the manager ids, one group per manager.
- **The templates** come from the items under [fields shown](#the-header-items), and each box uses one as [templates](#templates) says. A field no record fills is deleted, even one a template shows, and the fields after it are numbered down.
- **Then every import is converted** as a chart from another edition is ([versions](versions.md#opening-a-chart-from-another-edition)). The program says it has to "Change the arrangement of fields in boxes", keeps [four fields](versions.md#the-four-fields-kept) and gives every box its own template 0 showing them. For an import that means: the fields the top box shows, in its order, then fields 0, 1, 2 and 3, then the fields of the other templates, until there are four. They are named Name, Title, Comment 1 and Comment 2 in the order they were picked, and shown in that order. A box keeps only the text of the fields its own template showed, so a file whose items show no fields comes in with empty boxes, and an amount after four text fields is lost. The conversion also removes hidden boxes, puts the box gaps back to 22, 22, 22 and 14, drops an underline and the name format, and makes a staggered row a plain row.
- **The title's three lines** become one text in a title part, separated by carriage returns: `Company\rOrganization\r1995`.

### The tree

- The top box is the first whose manager no record has. Every record with id 1 uses the top box's template, wherever it is in the tree; that template is one of its own (the ordinary one less the amounts hidden at the top) only when some shown amount is hidden at the top and another isn't, and the conversion then takes all its fields first.
- **Orphans**, the other boxes whose manager no record has, all go under one box: the first box without subordinates, taking the groups in the order the reader makes them (the top group, then each manager's group at its first subordinate's record) and each group's boxes in order. An orphan's group doesn't take its new manager's subordinate style (fields 12 and 13).
- **Group styles.** A group takes its manager's fields 12 and 13; without them, item `0x0F`'s styles count up from the bottom of the manager's own branch, so a group whose boxes have no subordinates is at the lowest level. "The lowest level" for templates and amounts means the same: a box whose manager's subordinates have none. Below a text list or a stack, every group is the same, through assistants too, until a box sets its subordinates' style itself. A branch starts at any box in a text list or stack group, an assistant too; an orphan doesn't join its new manager's branch.
- A group's children are in the order of their parent boxes, the group below the silent position last.

### Assistants

Assistants are split off depth first, the groups below a group before the group itself: a group's assistants stay in it, now an assistant group, and its other boxes go to a new group below its silent position.

A group's lines are kept by place, not by box, so which drop each segment gets depends on what moved:

- **A stack** moves nothing: the group below keeps the whole group's lines, and the assistants the first of them, one per assistant.
- Otherwise it compares how many levels of groups hang below each side once split (the boxes below a silent position count a level further down). When the assistants' branches reach deeper, the group below keeps the whole group's lines; when the other boxes' do, the assistants keep the first of them; when they are as deep, each group has its own boxes' lines.
- A hidden box without subordinates has already left the group, unless it is a stack.

### Hidden boxes

After the split, each hidden box is taken out in record order:

- **With no subordinates** it leaves its group, which goes if nothing is left in it. A stack keeps the hidden box's line and the other boxes' places.
- **With one subordinate**, that box takes its place and has no line of its own (the group's line).
- **With several**, they take its place in its group, keeping their lines; when it was alone, their group takes its group's place.
- **With assistants**, below a group that isn't an assistant group: the assistants take its group's place, and its group's other boxes go below their silent position, ahead of the boxes already there.
- **With assistants, below assistants** (its group is below an assistant group's silent position): its assistants join that assistant group, and the boxes below its own silent position join its group's.

### Text alignment

- An empty text is centred, or right-aligned in a text list.
- Text outside a template's markers (fields 6 to 9, item `0x29`) is left-aligned for fields 6 and 8 and right-aligned for 7 and 9: each pair shares a line. A box showing only amounts (field 9) aligns fields 6 to 9 the same way, though its template frames them.
- In a stack, and in an assistant group below one, text is left-aligned.
- Otherwise amounts follow item `0x48` and text item `0x28`.

## Reading

- Split the file at NULs and decode each string as code page 437. Count items from 3, and remember that version 300 skips some.
- After item `0xBF` (`0xAD` in version 300), skip strings up to an empty one before the records.
- Read numbers as `atoi` does, so `7x` is 7 and `x9` is 0.
- A reader that wants the chart the program would show should apply the [text line](#text-lines) rules and the [import](#importing) steps; one that wants what the file says should keep the lines as they are, as the C# reader does.

## Versions

| Version | Differences |
|---|---|
| 300 | No items `0x6A`–`0x7A` or `0xAE`–`0xBF`: after item `0x69` the next string is item `0x7B`, and the header ends after item `0xAD`. So a version 300 file has no field names for fields 0–11, no title lines in part 1, no paper size or orientation, no font styles, no item `0x74` and no amount levels (`0x75`–`0x7A`). |
| 400 | All items. |
| 499 | All items; item `0x55` is read as well. |

## Evidence

The `.ORG` reader is the `IOP*` routines ([program](../reverse-engineering/program.md#opening)), installed by `0x4BF56D`. Experiments are in `Harness/tests/test_findings.py` (`-k org_`); `orgharness.orgfile` builds the files.

- **Header.** `IOPInit` (`0x485922`) reads 8 bytes, splits them at `0x4852E0` and compares the parts with `lstrcmpiA` against `ORG` (`0x53184C`), `300` (`0x531850`), `499` (`0x531854`, `0x531858`) and `400` (`0x53185C`). Version 300 sets `0x53183C`. It then reads the rest of the file into a buffer of at most 32000 bytes (`0x7D00`), re-reading as it goes. Tried: 299, 301, 399, 401, 450, 498, 500 and `abc` refused; `org` and `Org` read.
- **Items.** The item counter is `[ebp-0x40]`. Items 4 to `0xAD` go through the jump table whose index is at `0x486912` and targets at `0x486872`; the default case `0x48683C` ignores the item. Item `0x69` sets the counter to `0x7A` and item `0xAD` to `0xBF` when `0x53183C` is set. Field names are copied by `0x485699`, which skips `<` and `>`. Item `0x6C` goes through the paper table at `0x485720` into the chart window's page size (DEVMODE paper sizes 1, 5, 9, 13, 39, 3, 24, 25, 26). Items `0x9B`–`0xA0` (`0x48682D`) set a scratch local. Items 4 and `0x0B` are stored at state offsets `0x74` and `0x18`, which no `IOP` routine reads. Items `0x10` and `0x27` set bits 1 and 2 of the record buffer's `+0x82` (`0x48638C`, `0x4863A8`), which `IOPGetRec` sets for every record (`0x487B91`); item `0x27` also clears the buffer's `+0x20`, which the box builder (`0x4BF244`) doesn't read. Neither the saved chart nor the printed one changes with any of them. Record fields 3, 4 and 14 go to locals of `IOPGetRec` that nothing reads (`0x487838`, `0x487846`, `0x4878B8`). Item `0x4C` is stored at `0x78` and copied into the title's settings at `0x485E4B`.
- **Settings by sweep.** Every item 3–`0xBF` but the title parts, and every record field 3–21, with values 1, 2 and 3, imported with the conversion skipped (its call at `0x4B3E11` patched out) and every record of the saved chart compared with a baseline's. Only the items and fields this page gives a meaning changed anything.
- **Alignment and labels.** Item `0x28` sets `0x52C3D8` (0 → 0, 2 → 2, else 6), which `IOPGetRec` gives each text field (`0x4881F4`); item `0x48` sets `0x52C3E0` for the amounts (not 0 → 2, else `0x52C3D8`). Items `0x49` and `0x47` set state `0x1C` bit `0x200` and state `0x28` bit `0x2000`, which `IOPLayout` passes to the template builder for the text and the amount lines. Measured: text-style properties 7 and 5 on the imported texts.
- **Group styles.** `0x52C3DC` holds item `0x0F` or `0x74`; field 12 goes to the chart's `+0x9A` when field 13 is set (`0x4887FB`). Measured: codes 1–6 give layout styles 1, 5, 6, 2, 3, 4; codes 7–15 the pairs in the table; 16–19 crash with a null read.
- **Box styles.** Item `0x22` sets `0x52C3D4`; the style switch for 2–7 sets the chart's `+0x48`–`+0x5C`, `+0x86`, `+0x92` and `+0x96`. Measured with field 8 set: 3 and 4 give the same saved chart.
- **Font styles.** `0x48676A` splits item `0x70` into state offsets `0x68`, `0x6C` and `0x70`, and `0x4853DF` maps 2 to 4 and 3 to 2. `IOPGetRec` gives field 0 the first, field 1 the second and other fields the third (`0x48816A`).
- **Amounts.** Items `0x35`–`0x3A` set state `0x28` bits `0x80 << i`, `0x3B`–`0x40` state `0xEC`–`0x100`, `0x41`–`0x46` bits `2 << i` (value 2 cleared, 2 and 3 raise message `0x4B` through `0x49C6F9`), `0x4B` bit 1. The amounts are formatted by `0x486DC7`.
- **Records.** `IOPGetRec` (`0x4873B8`) reads fields 1–17 with `atoi` (`0x52308F`) through the switch at `0x4878F0`, the lines into 62-byte slots, and converts each with `OemToCharA` when the chart's `+0xCA` is set (`0x48814F`). `IOPBuildTree` (`0x489243`) matches managers by formatting ids with `%d` and comparing with `lstrcmpiA`, and deletes unused fields (`0x4D992F`).
- **Text lines.** The `0xED` test is at `0x487C3E`: `movsx eax, byte` then `cmp eax, 0xED`. The marker tests are `0x487CAA`–`0x487DC4`; `0x531840` remembers a `)` line. The join is at `0x487EAF`: it copies with `0x522244` to the `[` and writes the NUL at `0x487F47`, one byte late.
- **Field 6.** Drawn: with field 6 = 0, 3, 4 or 9 the box's drop isn't drawn; with 1 it is, solid; with 2 dotted (`Org/LineStyles`).
- **Templates.** `IOPLayout` (`0x48A1E0`) builds the templates with `0x4898C8` from state `0x1C` (the ordinary set: fields 0–5 and bits `0x40`–`0x200` from items `0x29`, `0x2A`, `0x2B`, `0x49`), `0x20` (grouped), `0x24` (assistant) and `0x28` (amounts, and bit `0x2000` from item `0x47`), into slots at `+0x2C`–`+0x5C` of its state: amounts alone (`+0x2C`), nothing (`+0x30`), each set with and without amounts (`+0x34`/`+0x40`, `+0x38`/`+0x44`, `+0x3C`/`+0x48`), field 0 alone (`+0x5C`), and each set less the amounts `0x48A181` finds at level 1 (`+0x58`) or 2 (`+0x4C`, `+0x50`, `+0x54`). `0x48A181` clears amount i's bit when item `0x75 + i`, stored at state `+0xD4`, equals the level. `IOPGetRec` picks assistants' (`0x488BB4`), field 9's (`0x488BF0`) and the top box's (`0x488C2F`) slots; the record switch at `0x4878F0` sends field 9 to `[ebp-0x9C]` and field 17 to `[ebp-0x34]`. The rest are picked as the tree is walked (`0x48B10D`), by the group's style through the switch at `0x48B4EF` (index table `0x48B511`, targets `0x48B501`): internal styles 3, 5 and 6 the grouped slots, 13 and 14 field 0 alone (`0x48B42D`, which also sets the box's `+0x2C` bit `0x800`), any other the ordinary; the level-2 slots go to boxes at the depth passed in, the chart's deepest. Measured by printing the import with the conversion skipped: `test_org_template_sets`, `test_org_amount_levels`, `test_org_field_17_hides_amounts_but_not_at_the_top_or_the_lowest_level`; samples `Org/TemplateSets`, `Org/TextListBranch`, `Org/AmountLevels`, `Org/HidesAmounts`.
- **Item `0x2C`.** Measured: with fields 0, 1 and 10 shown, the lines print as 1, 10, 0 (`test_org_item_2c_puts_the_name_last`, sample `Org/NameLast`).
- **Item `0x55`.** Its handler (`0x4866A5`) stores it at state `+0x60` when the version is 499 (`+0x64`, from `0x485B74`). `IOPGetRec` gives field 0 that name format and flag `0x4000` (`0x4881A7`), and `IOPLayout` makes the field named `Name` (compared with `lstrcmpiA` against `0x531868`) a Name field (kind `0x12`) with it (`0x48AD39`). Measured in `test_org_item_55_is_the_name_format`; sample `Org/NameFormat`.
- **Codes 14 and 15.** Measured on four- and five-level trees: groups styled 2, 2, 6 and 3, 2, 6 (`test_org_lowest_level_codes_style_three_levels`, sample `Org/LowestLevelStyle14`).
- **Deleted fields.** A field shown by the ordinary templates but empty in every record is gone from the saved chart: the next field is named `Untitled3` (`test_org_fields_no_record_fills_are_deleted`).
- **The four fields.** The conversion picks them in `0x4997F1`; [versions](versions.md#the-four-fields-kept) has the rule. For an import, the importer's template 0 lists fields 0–3. Measured in `test_org_conversion_keeps_four_fields_the_top_box_first` and samples `Org/AmountLevels` (the middle box prints amount 1 before amount 0) and `Org/FiveFields` (the amounts are lost).
- **Conversion.** `OEMOpenChart` calls the conversion `0x49A311` after every import, from `0x4B3E11`. It reports "Change the arrangement of fields in boxes" (string `0x2CF4`) and remakes the boxes through `0x4991B0`. The samples show the losses: `Org/HiddenBox` has no hidden box, `Org/GroupStyle1` a plain row, `Org/FontStyles` no underline, and gaps imported as 11 are saved as 22.
- **Paper and orientation.** `0x485720`, called from `IOPInit` at `0x486C5D`, sets the chart window's DEVMODE: `dmPaperSize` from the table and `dmOrientation` 1 when state `+0x80` is 0 (item `0x6B` = 2, `0x48672E`), else 2. Read at `0x4858F9`: item `0x6C` = 2 and `0x6B` = 2 give paper 9 and orientation 1; by the end of the open both are 1 and 2 again (`test_org_paper_and_orientation_reach_the_printer_settings_only_while_reading`).
- **Title parts.** Text in items `0x7F`–`0x8E` loops in `GetTextExtentPointA` (`0x4E8289`, `0x4F32CD`) under `0x4D3558`.
- **Building the chart.** The C# importer (`OrgPlusImport`) writes the chart the program saves after the import and the conversion, and is checked byte for byte against the program on the 27 samples in `Samples/Generated/Org` and on about 390 random charts (`Harness/orgharness/orgcorpus.py`, the `OrgImportTests` corpus test). Of the 197 without marker lines, all but two match; the two are noted in [open questions](../reverse-engineering/open-questions.md).
- **Lines.** A group's line records are its [segments](structure.md#the-lines-section)' style flags (`+0x10` of a 20-byte segment; the group's count at `+0x9C`, its segments at the offset in `+0xA0`), which the saver `0x46B95B` writes through `0x46D162` when they differ from the default. Flag `0x400` is dotted, `0x800` no line and `0x1000` dashed. They stay with the segment's place when boxes move, which the cases in `test_org_assistant_split_lines` show: a stack keeps them all; a row re-numbers them unless one side's branches reach deeper.
- **Hidden boxes.** `test_org_hidden_box_subordinates` measures each case: an only subordinate taking the place with no line, assistants joining the assistants above, a stack keeping the line.
- **Orphans.** `test_org_orphans_go_under_the_first_leaf`: an orphan goes under the first box without subordinates in the reader's group order, and its group is a row even when the new manager's field 13 sets another style.
- **Box style carry-over.** `test_org_no_border_keeps_the_dashed_line`: after a dashed box, a box with style 7, or the chart's style 7, has a dashed border line; style 0 or 6 has a solid one.
- **Alignment.** `test_org_alignment_outside_the_markers`: with item `0x29`, field 6 is left-aligned and field 7 right-aligned on their shared line.
