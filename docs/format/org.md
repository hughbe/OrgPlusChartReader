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
| 2 | **Manager id**: the id of the box's manager. Ids are compared as the numbers they read as. When records share an id, a manager id names the first of them, taking the groups in the order their manager ids first appear in the file and each group's records in order. The first box whose manager no record has is the **top box**, and every box with the same manager id is in its group. Any other box whose manager no record has is an **orphan** ([the tree](#the-tree)). |
| 3, 4, 14 | Read and never used. |
| 5 | **Kind**: 0 an ordinary box, 1 a hidden box, 2 an assistant. |
| 6 | **The box's drop**, the line from the joining line down to it: 1 the group's line, 2 dotted, 0 or any other value no line. The program saves 0 as a [segment](structure.md#the-lines-section) of line style 0 and 2 as one of style 3 (dotted); for 1 it writes no segment. |
| 7, 8 | **Box style**: field 8 not 0 gives the box field 7's [box style](#box-styles) instead of item `0x22`'s. A box with no border keeps the border line, dashed or solid, of the record before it. |
| 9 | Not 0: the box shows no text lines, only its amounts. Assistants ignore it. |
| 10, 11, 15, 16 | Not read. |
| 12, 13 | **Subordinate style**: field 13 not 0 gives the group of the box's subordinates field 12's [group style](#group-styles). Codes above 6 set nothing. |
| 17 | Not 0: the box shows no amounts, unless it is the top box, or is at the chart's deepest level in a group whose style its manager's field 13 doesn't set, or sets to a column, pairs or fours. With field 9 the box shows nothing. |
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

"The lowest level", for templates and amounts, is the chart's deepest level: the boxes as far below the top box as any, whatever branch they are in. A box at the bottom of a shorter branch isn't at it.

### Text lines

The twelve lines fill fields in pairs: line 2i fills field i and line 2i + 1 fills field 6 + i, so lines 0, 2, 4 and 6 are fields 0–3 (the Name, Title, Comment 1 and Comment 2 the conversion names them) and the odd lines fields 6–11. Amount i fills field 12 + i.

Before that the reader changes some lines:

- **A line ending in `[`** has the next line copied over the `[`, so `Ann[` followed by `Lee` is `AnnLee`. The next line keeps its own text too. Line 11's next is amount 0. The copy's NUL is written one byte past the end, so the line keeps whatever byte came after its own NUL: an empty next line leaves `T[` as it was.
- **A line starting with `@`, `^`, `]`, `>` or `)`**, or with `#` followed by nothing, `:`, `S` or `s`, is a **marker line**, and the reader marks the chart as having them. A `#` marker line is emptied; so is a `)` line unless the line before was a `)` line too. The other marker lines keep their text, which the program then treats as [markers](#marker-lines).
- The reader tests whether line 0 starts with byte `0xED`, to empty all twelve lines, but compares the byte sign-extended, so the test never matches and `0xED` lines are kept.

Text is in the OEM code page: the program converts it with `OemToCharA`, so `82` is é and `9C` is £.

## Importing

What the 1995 build makes of a file:

- **The tree** comes from the manager ids, one group per manager.
- **The templates** come from the items under [fields shown](#the-header-items), and each box uses one as [templates](#templates) says. A field no record fills is deleted, even one a template shows, and the fields after it are numbered down.
- **Marker lines** then change boxes and templates, in a chart that has them ([marker lines](#marker-lines)).
- **The chart is laid out** before the conversion, and refused, with "Your chart cannot exceed the MS Organization Chart size limit (22 x 17 inches)", when it passes the [maximum chart size](reading.md#maximum-chart-size) that opening a chart has: 2880 × 2160 view units. A row of 31 default boxes imports and one of 32 doesn't; so does a chain of 22 boxes and not one of 23. The limit is the program's, not the format's, so the C# importer converts these charts as it does any other, as the reader [doesn't apply](reading.md#what-the-original-program-refuses) the program's refusals of a file it opens. The converted chart shows fewer fields and is often smaller, but one past the limit won't open in the program.
- **Then every import is converted** as a chart from another edition is ([versions](versions.md#opening-a-chart-from-another-edition)). The program says it has to "Change the arrangement of fields in boxes", keeps [four fields](versions.md#the-four-fields-kept) and gives every box its own template 0 showing them. For an import that means: the fields the top box shows, in its order, then fields 0, 1, 2 and 3, then the fields of the other templates, until there are four. They are named Name, Title, Comment 1 and Comment 2 in the order they were picked, and shown in that order. A box keeps only the text of the fields its own template showed, so a file whose items show no fields comes in with empty boxes, and an amount after four text fields is lost. The conversion also removes hidden boxes, puts the box gaps back to 22, 22, 22 and 14, drops an underline and the name format, and makes a staggered row a plain row.
- **The title's three lines** become one text in a title part, separated by carriage returns: `Company\rOrganization\r1995`.

### The tree

- The top box is the first whose manager no record has. Every record with id 1 uses the top box's template, wherever it is in the tree; that template is one of its own (the ordinary one less the amounts hidden at the top) only when some shown amount is hidden at the top and another isn't, and the conversion then takes all its fields first.
- **Orphans**, the other boxes whose manager no record has, make one group for each missing manager id. The groups go in, in the order the reader makes them, each under the first box without subordinates at that moment, which can be an orphan placed before it. The search takes the groups in the order the reader makes them (the top group, then each manager's group at its first subordinate's record), orphans' groups not yet placed included, and each group's boxes in order. An orphan's group is a row: it takes neither its new manager's subordinate style (fields 12 and 13) nor item `0x0F`'s, though it counts as a level for the groups above it.
- **Refused orphans.** The program shows a message and opens nothing when:
  - the first box without subordinates is one of the orphan group's own boxes, or below them;
  - an orphan group in which any box isn't an assistant ends up with subordinates, its own records' or a later orphan group. A box that is its own manager is such a group.

  An orphan group of assistants alone may have subordinates. An orphan that shares its id with another box is refused by these rules too: a manager id names the first box in group order ([evidence](#evidence)) with that id, and an orphan group not yet placed counts in that order at its first record.
- **Group styles.** A group takes its manager's fields 12 and 13; without them, item `0x0F`'s styles count up from the bottom of the manager's own branch, so a group whose boxes have no subordinates is at the lowest level. Below a text list or a stack, every group is the same, through assistants too, until a box sets its subordinates' style itself. A branch starts at any box in a text list or stack group, an assistant too; an orphan doesn't join its new manager's branch. The reader decides whether a box's subordinates' group is in a branch once, when it has both read the box and made the group (at the box's first subordinate): the group joins the branch the box's group is in by then, so a box whose record comes before its manager's passes no branch on. A box's own text list or stack (fields 12 and 13) starts a branch only if the reader read the box before its first subordinate; otherwise the group is still a text list or stack, but the groups below it keep their own styles. Item `0x0F` makes text lists and stacks only at the lowest level, whose boxes have no subordinates, so they start no branch.
- A group's children are in the order of their parent boxes, the group below the silent position last.

### Assistants

Assistants are split off depth first, the groups below a group before the group itself: a group's assistants stay in it, now an assistant group, and its other boxes go to a new group below its silent position.

The program copies the group, takes the assistants out of the copy, which becomes the group below the silent position, and takes the other boxes out of the original. Lines stay with their segments, which [move](#moving-lines) as the boxes go:

- **A stack** moves nothing: the group below keeps the whole group's lines, and the assistants the first of them, one per assistant.
- **Other styles**: the group below loses the assistants' segments run by run, from the first, and the assistant group writes its own boxes' lines.
- A hidden box without subordinates has already left the group, unless it is a stack.

### Hidden boxes

After the split, the program takes the hidden boxes out group by group, each group after the branches below its boxes. In a group it goes through the boxes in order. Each hidden box's subordinates go in after it, and the hidden boxes are then deleted together, a run at a time from the last. Last, the assistants of hidden boxes are moved. So a box's hidden subordinates go after all their branches: those below the assistants' silent position first, and in each group the ones with assistants last, unless every box in the group is hidden. A hidden box counts as having assistants when its subordinates are assistants once the branches below it are done: its own assistants, or a hidden subordinate's that take its group's place (when its subordinates are all hidden, the first of them with subordinates decides).

- **With no subordinates** it leaves its group, which goes if nothing is left in it. A stack keeps the hidden box's line and the other boxes' places.
- **With subordinates**, they go in after it and [take their lines](#moving-lines) from their own group. An only subordinate in a row, whose group's layout has no segment for it, and every box from a stack have the default line.
- **In a group whose boxes are all hidden**, the first hidden box's subordinates' group is the target: it takes the group's place with its own lines, and the later hidden boxes' subordinates go in at its end.
  - When the target is an assistant group, assistants join its assistants and other boxes go at the end of the boxes below its silent position. Below an assistant group's silent position, the target then joins the assistants above as one hidden box's assistants do (below), once the group's hidden boxes are done.
  - When it isn't, the program loses the later hidden boxes' assistants. If the first of them to have assistants has other subordinates too, the program loses the whole branch: see [a lost branch](#a-lost-branch). Once it has lost assistants alone, a later hidden box's other subordinates go in at the target's end.
- **With assistants**, below a group that isn't an assistant group, the hidden box's subordinates are the target, as in a group whose boxes are all hidden: a later hidden box's assistants join the target's assistants and its other boxes go at the end of those below the target's silent position. Once the group's hidden boxes are deleted, the target takes the group's place, and the group's other boxes go in ahead of the boxes below the target's silent position. Among them a box that was alone there loses its line, its layout having no segment to move.
- **With assistants, below assistants** (its group is below an assistant group's silent position): the same, except that once the group's hidden boxes are deleted the target's assistants go in after that group's assistants, and the group's boxes go in ahead of the boxes below the target's silent position.

#### A lost branch

When the program loses a branch, the group goes with its target, what joined the target, and every later hidden box's subordinates. What happens next depends on the box above the group:

- **A hidden box** is left with no subordinates, and the pass goes on.
- **A box that isn't hidden, or a silent position**, still names the group, and looking it up fails. The program stops taking out hidden boxes: every group the pass is in returns at once without deleting its hidden boxes. So the hidden boxes it hasn't come to stay in the chart, still hidden, with their subordinates below them. If one of those groups had already come to a hidden box, with subordinates or none, the program refuses the chart, with only the [conversion's](#importing) notice.

### Moving lines

A group of *k* boxes has 4*k* + ⌊*k* / 2⌋ + 4 line segments: one from above, one per box, then those its layout adds (a row's or a column's joining lines, the lines between pairs' rows), then spare ones. An assistant group counts its silent position as its last box. A box's own segment holds its drop (field 6); the others start with the default line. The layout uses the first *V* of them:

| Style | *V* |
|---|---|
| Row | 2*k* + 1; 1 for one box |
| Column, text list | 2*k* |
| Pairs, and an assistant group's *a* assistants | 1 + *a* + ⌊(*a* − 1) / 2⌋, *a* = *k* for pairs |
| Fours | 2 for one box, 6 for two, *k* + 3 + 2⌈*k* / 4⌉ above |
| Stack | Its segments never move |

- **Taking out** a run of *r* boxes at place *p*: the segments from *V* on become default. The segments from *p* + 1 + *r* up to *V* move down by *r*, and then those from *p* + *k* + 1 + *r*, *k* counted before. When the box count changes, the group's segments are cut or extended to the new count and the layout counts all of them until it lays the group out again. So after the first run every segment moves, and lines left past the boxes stay where they are.
- **Putting in** *c* boxes at *p* from another group: the segments from *p* + 1 up to *V* move up by *c*, and the *c* opened become default; then the same from *p* + *k* + 1, *k* counted after. Each of the first *c* takes the source group's segment 1 + *i* when its own place *p* + 1 + *i* is below the source's *V*. Each of the second *c* takes the source's segment *k*′ + 1 + *i*, *k*′ the source's boxes, when that place is below the source's *V*. A stack's segments are never taken. The group then grows to its new count, all of it counted.
- **Grown segments** get the default flags and nothing else: their pens keep whatever bytes were there, so a segment can come out as a line record although no box gave it one. The bytes depend on what the program did before, even on charts opened earlier, so a reader can't reproduce them; the C# importer writes the default line.

### Text alignment

- An empty text is centred, or right-aligned in a text list. The group is the one the box is written in, except for an assistant that shows none of the [four fields kept](versions.md#the-four-fields-kept) beside another assistant that shows text: the empty texts of the fields its template shows go by the group it was read into, before the assistants were split off, so in a text list they are right-aligned. In a chart with marker lines, that leaves out the fields no assistant at its level uses.
- Text outside a template's markers (fields 6 to 9, item `0x29`) is left-aligned for fields 6 and 8 and right-aligned for 7 and 9: each pair shares a line. A box showing only amounts (field 9) aligns fields 6 to 9 the same way, though its template frames them.
- In a stack, and in an assistant group below one, text is left-aligned.
- Otherwise amounts follow item `0x48` and text item `0x28`.

### Marker lines

In a chart with marker lines the program goes through the groups, each after the groups below its boxes, and through each box's fields in order, acting on the first character of each:

- **`^`**: a field of the box's template whose text starts with `^` is emptied before the others are looked at. The field still counts as one the top box shows when the conversion picks its [four fields](versions.md#the-four-fields-kept).
- **`@`**: on the frame's first line the text stays, its `@` made a space (or `@@` two spaces), at font size code 1. The frame's first line is the first entry between the template's markers whose field some box at the same level uses, with text that doesn't start with `^`; a line taken out of the template before counts. Assistants count apart from the other boxes at their level. Any other `@` line takes its field out of the box's template and loses its text.
- **`]`**: takes its field out of the box's template, and the text goes.
- **`>`**: in a box without subordinates, the line and each later one among the first twelve fields that starts with `>` become boxes in a text list below the box, each showing its line's text with the `>` moved to the end, in the chart's first field. The box loses those lines' fields, and its later fields aren't looked at. The new groups are numbered after all the others, in the order they were made. A box with subordinates keeps its `>` line as text.
- **`)`**: hides nothing. The reader has already emptied the first of a run of `)` lines ([text lines](#text-lines)).

An `@` or `]` line that takes a field out gives the box its own copy of its template first. When that template has no rows, the 1995 build reads past it while it lays the copy out: whether it then faults depends on where the program's own item store put its items, so nothing in the records predicts it. Corpus chart `001-0029` is one.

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
- **Building the chart.** The C# importer (`OrgPlusImport`) writes the chart the program saves after the import and the conversion, and is checked byte for byte against the program on the 42 samples in `Samples/Generated/Org` and on the 390 of 400 random charts the program imports (`Harness/orgharness/orgcorpus.py`, the `OrgImportTests` corpus test), all of which match. The program refuses the other ten, or crashes on them ([open questions](../reverse-engineering/open-questions.md#importing-org)).
- **Lines.** A group's line records are its [segments](structure.md#the-lines-section)' style flags (`+0x10` of a 20-byte segment; the group's laid-out count at `+0x98`, its count at `+0x9C`, its segments at the offset in `+0xA0`, its box count at `+0x8C` and its internal style at `+0x34`), which the saver `0x46B95B` writes through `0x46D162` when `0x46F6D2` finds their style bits (`0x1C00`) or pen differ from the default. Flag `0x400` is dotted, `0x800` no line and `0x1000` dashed.
- **Moving lines.** `0x426956(group, delta, place, source, source place, …, default)` moves the segments. For a delete (delta < 0) it resets [*V*, count) to the default and memmoves `seg[place + 1 …]` from `seg[place + 1 + r …]` up to *V*, then again from `place + k + 1`. For an insert it memmoves up to *V*, sets the new segments to the default, and copies the source's in the first area while `place + 1 + i` is below the source's `+0x98`, in the second while `k′ + 1 + i` is. The style switch skips internal styles 4, 9, 14 (stack), 19, 28 and 33, for the group and for the source. The box delete `0x4294D2` calls it, then `0x42799D` resizes the segments to 4*k* + *k*/2 + 4, setting `+0x98` and `+0x9C` to the new count when it changes (it appends default segments when growing, `0x427B3A`). *V* per style was read from `+0x98` at the saver on charts of each style (assistant groups are internal style 25, the silent position counted in `+0x8C`). The split `0x417E0C` copies the group (`0x4752D5`, `0x47954D`), takes the assistants out of the copy (`0x417C0F`), takes the other boxes out of the original, then inserts the silent position (`0x426DD1`) and frees the copy. Measured in `test_org_assistant_split_lines`, and against the C# importer on 104 small pairs orders and random pairs groups with hidden boxes.
- **Windows shrinks a block in place.** `0x4294D2` keeps a pointer to the group across the resize, which shrinks the group's block (`0x427C9D` → `0x475884` → `0x4740BC`, `GlobalReAlloc` with `GMEM_MOVEABLE` and no lock held), and moves the segments through it. Windows' heap shrinks a block where it is, so the move lands in the group. The harness's `GlobalReAlloc` used to move every block, so the move landed in the freed copy whenever the hidden box had subordinates, which looked like a rule about how deep each side's branches reach. It now shrinks in place.
- **Grown segments.** The resize `0x42799D` grows the group's block (`0x47566D`), moves the data after the segments up, and sets only each new segment's flags (`+0x10`, the loop at `0x427B55`). The reduced random chart `A:2,B:3:2:1,C:4:3:2,G:7:3,K:10:2:0:0,D:13:2:1,H:15:13:2,J:18:13` gave a second style-0 line record in `K G J` after some charts and none after others in the same emulator.
- **Hidden boxes.** `0x40C548` is recursive: for each box of a group it first recurses into the group below (`0x40C879`), then for a hidden box with subordinates either inserts them after it (`0x4191F5` from `0x40CB1B`, the copy at `0x418FB7`/`0x4194BA`) or, when every box is hidden (`[ebp-0x78]`, set by the loop at `0x40C608`), keeps the first subordinates' group as the target (`[ebp-0x48]`) and puts the later ones in at its end (`0x4191F5` with place −1, `0x40CAD4`). Measured with names shown (`test_org_hidden_boxes_all_hidden`, sample `Org/HiddenTarget`): an assistant target below assistants gathers the later hidden boxes' assistants and boxes before it joins the assistants above, so the lines it copies are its own after those inserts; only a later hidden box's assistants lost after an earlier hidden box's assistants alone were lost. `test_org_hidden_box_assistants_are_the_target` measures a later hidden box's subordinates joining the target of an earlier one with assistants, in a group not all hidden. The deletes are the loop from the last box at `0x40CD5C`, calling `0x4294D2` from `0x40CEB7` for each run. The assistants move after it, in `0x408ED3` (`0x40CF07`). `test_org_hidden_box_subordinates` measures the cases: an only subordinate taking the place with the default line, assistants joining the assistants above, a stack keeping the line. `test_org_hidden_box_lines` measures the moves. Beyond the corpus, the C# importer matches the program on about 460 random trees of up to four levels with hidden boxes, assistants and orphans anywhere, refusals included, and on the earlier mismatches reduced from about 600 more.
- **A lost branch.** No call fails when the branch is lost: the target is lost without an error. When the box above the group isn't hidden, the group's next use is the lookup `0x476B89(…, 0x65, group id)` at `0x40CC22`, which returns `0xB` for the group that has gone; `0x40C548` tests `[ebp-0x34]` after each call and jumps to `0x40CFB1`, which skips its deletes, its assistant moves and its target, and each caller up the recursion (`0x40C879`, then `0x40D5EE`) does the same. For a hidden box, the lookup at `0x40C977` failing only skips its subordinates (`0x40C986`). A box the pass never deletes keeps its hidden flag (`0x0051` offset 6). `test_org_lost_branch_stops_the_hidden_pass` (sample `Org/LostBranch`): with A over P and a hidden Q after it, Q stays with its subordinate; below a silent position the hidden H1 stays; with P hidden the pass goes on; with a hidden box, with subordinates or none, before P in A's group or before P's manager, the import ends after the conversion's notice and saves nothing.
- **Orphans.** `test_org_orphans_go_under_the_first_leaf`: an orphan goes under the first box without subordinates in the reader's group order, and its group is a row even when the new manager's field 13 sets another style. `test_org_orphan_groups_go_in_one_at_a_time` (sample `Org/OrphanGroups`): two assistant orphans with different missing managers, the second under the first. A group record's fourth and fifth `u16`s are its parent group and the number of the box above it, the boxes numbered in the order the file writes them, silent positions included.
- **Box style carry-over.** `test_org_no_border_keeps_the_dashed_line`: after a dashed box, a box with style 7, or the chart's style 7, has a dashed border line; style 0 or 6 has a solid one.
- **Alignment.** `test_org_alignment_outside_the_markers`: with item `0x29`, field 6 is left-aligned and field 7 right-aligned on their shared line. `test_org_empty_assistant_in_a_text_list` (sample `Org/EmptyAssistant`): an empty assistant's Title is right-aligned only beside an assistant that shows text.
- **Marker lines.** After the templates, `0x4BD2D2` walks the groups, each after the groups below its boxes, and acts on each field's first character: `0x4BCCE0` handles `@` and `]`, `0x4BCEA4` and `0x4BCF76` make a `>` line's boxes. `0x4BDBF0` builds the table of fields used at each level, `used[field][level + 50 × assistant]` (the box's `+0x2C` bit 1), from text that is not empty and doesn't start with `^`, and `0x4BE013` makes each level's templates from it. The `)` test at `0x4BDACA` is for internal styles `0xE` and `0x21`, which no import has. Measured: `test_org_marker_lines_in_a_box`, `test_org_at_line_on_the_first_line_its_level_uses`, `test_org_greater_than_lines_make_a_text_list`, `test_org_close_bracket_lines_never_hide_a_box`; samples `Org/MarkerLines`, `Org/GreaterThanLines`, `Org/AtLineLevel`.
- **Too large.** The import's layout (`0x4375BE` from `0x4BEF6F`, through `0x438614` and `0x421A80`) reaches the row routine `0x421E72`, which returns error `0x67` when a group's rectangle at `+0x1C` is more than `0x870` high (`0x425BB1`) or `0xB40` wide (`0x425BC7`), or when a row's width so far, `[ebp-0xE0]`, passes `0xB40` (`0x425405`); `0x4BE2D9` shows the message for it through `0x4AE776`. Over the 400 random corpus charts the program refuses exactly the 8 where a group's rectangle or a row's running width passes the limit; the largest it accepts are 2822 wide, 2140 high and a running width of 2045. `test_org_too_large_is_refused`: a row of 31 subordinates is 2861 wide and imports, and one of 32 stops when the row reaches 2883; a chain of 22 boxes is 2134 high and imports, one of 23 is 2231 and doesn't.
- **Templates with no rows.** `0x4BCEA4` copies the box's template (kind `0x67`) into a new item and points the box at it (`+0xBC`), from `0x4BD93C` on an `@` or `]` line. The walk `0x43808E` then calls `0x42AA07` on it, which takes the row table at the template's `+0x38` and row count at `+0x30`; with neither, it reads the template's own header as the table and takes the dword at `+4` as the first row. That dword is the item store's link (`0x4762E9` and `0x476284` write a `u16` at `+4` and the next item's position at `+6`), and when the position's low word is `0x8000` or more the row is negative and `0x42AB41` reads about 2 GB away. In corpus chart `001-0029` the template is 60 bytes; removing records changes the positions, so it crashes with some and not others. `test_org_marker_line_on_an_empty_template_reads_the_item_store` keeps three of its records and an assistant: with the assistant the position is `0x83C0` and the program faults, and without it the chart imports. ❓ Whether Windows faults at that address too is untested.
- **The deepest level.** `IOPGetRec` gives field 17 template -2 and other boxes -1 (`0x488BB4`–`0x488C85`). Where a group's style is set (`+0x34` not -1, the manager's field 13), the tree builder `0x488D6B` gives each box still below 0 a template by that style at `0x489049`: -2 the grouped set less amounts (`+0x44`) for a column, pairs or fours, else the ordinary less amounts (`+0x40`); -1 those sets with amounts; field 0 alone (`+0x5C`) for internal styles 13 and 14. The walk `0x48B10D`, driven by `0x48B595`, takes the deepest level from `0x48B565` (the largest group `+0x3C`) and gives the level-2 slots only to groups at that level, overriding a set template for a column, pairs or fours unless it is amounts alone or nothing. Measured: `test_org_amount_levels_count_from_the_charts_deepest_level`, `test_org_field_17_at_the_deepest_level`; samples `Org/DeepestLevel`, `Org/Field17DeepestLevel`.
- **Shared ids.** `test_org_shared_ids_name_the_first_box_in_group_order` (sample `Org/SharedIds`): W's manager id 6 names Shallow, whose group (manager 1) comes before Deep's (manager 5), unless Deep's record comes before any record managed by 1.
- **Branches and record order.** `test_org_text_list_branch_follows_record_order` (sample `Org/BranchOrder`): with box 2 setting a text list and a chain below it, a box whose record comes before its manager's leaves its subordinates' group a row, whatever comes after, and with box 3's record before box 2's every group below the text list is a row. Corpus chart `001-0338`, reduced, showed both.
- **Orphans with subordinates.** `test_org_orphan_with_subordinates_is_refused`: the program shows "Unable to complete operation…" when an orphan group with any box but assistants has subordinates (its own, or a later orphan group placed under it), or a message with no text of its own when the first box without subordinates is the orphan group's own box or below it, and saves nothing. Corpus chart `001-0016`, whose record 10 is its own manager, is refused the same way. With records A (1), N (21, manager 1), B (21, manager 18), C (30, manager 21), C's manager is N, but B's group comes before C's, so B is the first box without subordinates and the program shows the F1 message; with B's record before N's, C's manager is B, whose group isn't all assistants, and it shows "Unable to complete operation…" (`test_org_orphan_groups_refused`).
- **Orphan groups.** `test_org_orphans_group_is_a_row` and `test_org_orphans_count_for_the_levels_above_them` (sample `Org/OrphanRow`): with item `0x0F` = 2 the orphan's group and the group above it are both rows.
- **Hidden-box order.** `test_org_hidden_boxes_go_after_the_boxes_below_them` (sample `Org/HiddenOrder`): with H2 below H1 and H1's record first, the group C moves into keeps number 2; taken out in record order it would be 5.
- **Pairs after a split.** The cases in `test_org_assistant_split_lines` with item `0x0F` = 5, and sample `Org/PairsSplit`: the pairs layout's *V* is short of the whole group's, so the segments past it stay where they were.
