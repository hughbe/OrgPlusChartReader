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

**Fields shown.** Each box's text sits in **fields** 0 to 17 ([records](#records) says which text fills which field). The program makes box templates from these items, so they decide which fields a box shows:

| Item | Meaning |
|---|---|
| `0x07`, `0x08`, `0x09`, `0x12`, `0x13`, `0x14` | Not 0: an ordinary box shows field 0, 1, 2, 3, 4 or 5, one line each. |
| `0x15`–`0x1A` | Not 0: field 0–5 shown in a second set of templates. ❓ Which boxes use them. |
| `0x1B`–`0x20` | 🟡 Not 0: field 0–5 shown in a third set of templates; setting one adds templates `0x13F5`, `0x13F6`, `0x1459` and `0x145A`. 🟡 They are for assistants. |
| `0x29` | Not 0: fields 6 and 7 on a first line and 8 and 9 on a last line, after the box's other lines. |
| `0x2A`, `0x2B` | Not 0: field 10, or field 11, on a line after fields 0–5. |
| `0x2C` | ❓ Not 0 moves field 6 out of the first place in templates that show fields 6 onwards. |

**Amounts.** A record has six amounts, which fill fields 12 to 17.

| Item | Meaning |
|---|---|
| `0x41`–`0x46` | Amount 0–5: 0 not shown, 2 consolidated and not shown, 3 consolidated and shown, any other value shown. The program can't import a consolidated amount: it says "MS Organization Chart will not import the consolidated amounts in your chart." |
| `0x35`–`0x3A` | Not 0: amount 0–5 has a currency sign, `$1234568`. |
| `0x3B`–`0x40` | Amount 0–5's decimal places. The amount is rounded: `1234567.891` with 2 is `1234567.89`, with 0 `1234568`. |
| `0x4B` | Not 0: every amount has thousands separators, `1,234,568`. |
| `0x47` | Not 0: every amount shows its field's label ([text-style](records/0x0061-text-style.md) property 5). |
| `0x48` | Not 0: the amounts are right-aligned. 0: they are aligned as the text is (item `0x28`). |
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
| `0x6C` | The paper size, 0 to 8: Letter, Legal, A4, B5, 14 × 11 in, 11 × 17 in, 17 × 22 in, 22 × 34 in and 34 × 44 in. The program sizes its page by it but doesn't save it: the chart it writes keeps paper size 1. |
| `0x6B` | 🟡 The orientation: 2 is one way, anything else the other. Like the paper size, it isn't saved. |

**Text.**

| Item | Meaning |
|---|---|
| `0x7B`–`0x7D` | Text: the chart title's three lines. |
| `0x4C` | The title's font: 1 bold, 2 bold at 18 points, any other value the plain 14 points. |
| `0x7F`–`0x8E` | Text: four lines each for the title's other parts, 0, 2, 3 and 5. Text in any of them sends the 1995 build into an endless loop as it wraps it, as text in those parts of an OPX title does. |
| `0xB4`–`0xBF`, `0xA1`–`0xA6` | Text: the [names](#field-names) of fields 0–11 and 12–17. |

**Items with no effect.** Items 3, 5, 6, `0x0A`, `0x0D`, `0x11`, `0x21`, `0x23`–`0x26`, `0x2D`, `0x2F`–`0x34`, `0x4A`, `0x4D`–`0x54`, `0x56`–`0x68`, `0x6A`, `0x6D`–`0x6F`, `0x71`–`0x73`, `0x7E`, `0x8F`–`0xA0` and `0xA7`–`0xB3` are read and ignored. Items 4 and `0x75`–`0x7A` are stored and never used. Item `0x55` is stored only in version 499 files and sets a value on the top box's first field; ❓ no effect has been seen. Items `0x0B`, `0x10` and `0x27` set program state that ❓ changes nothing the program saves.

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

14 and 15 give a column over a stack, as 9 does.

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

### Font styles

Item `0x70` is read as a number and split into hundreds, tens and units. The hundreds digit styles every box's field 0 (the name), the tens digit field 1 (the title) and the units digit every other field: 1 bold, 2 underline, 3 italic, 0 normal. So `132` makes names bold, titles italic and the rest underlined.

## Records

Fields are numbered from 1. All but the text lines and amounts are numbers, read with `atoi`.

| Field | Meaning |
|---|---|
| 1 | **Id**. Other records name the box by it. |
| 2 | **Manager id**: the id of the box's manager. Ids are compared as the numbers they read as. A box whose manager no record has is at the top. |
| 3, 4, 14 | Read and kept, ❓ never used. |
| 5 | **Kind**: 0 an ordinary box, 1 a hidden box, 2 an assistant. |
| 6 | **The box's drop**, the line from the joining line down to it: 1 the group's line, 2 dotted, 0 or any other value no line. The program saves 0 as a [segment](structure.md#the-lines-section) of line style 0 and 2 as one of style 3 (dotted); for 1 it writes no segment. |
| 7, 8 | **Box style**: field 8 not 0 gives the box field 7's [box style](#box-styles) instead of item `0x22`'s. |
| 9 | Not 0: the box shows no text lines, only its amounts. |
| 10, 11, 15, 16 | Not read. |
| 12, 13 | **Subordinate style**: field 13 not 0 gives the group of the box's subordinates field 12's [group style](#group-styles). Codes above 6 set nothing. |
| 17 | 🟡 Not 0 gives the box another template. ❓ No effect has been seen. |
| 18–21 | Not read. |
| 22–33 | **Text lines** 0 to 11. |
| 34–39 | **Amounts** 0 to 5, as text: `12.5`. Formatted by the [amount items](#the-header-items). |

The record with id 1 gets the top box's template.

### Text lines

The twelve lines fill fields in pairs: line 2i fills field i and line 2i + 1 fills field 6 + i, so lines 0, 2, 4 and 6 are fields 0–3 (the Name, Title, Comment 1 and Comment 2 the conversion names them) and the odd lines fields 6–11. Amount i fills field 12 + i.

Before that the reader changes some lines:

- **A line ending in `[`** has the next line copied over the `[`, so `Ann[` followed by `Lee` is `AnnLee`. The next line keeps its own text too. The copy's NUL is written one byte past the end, so the line keeps whatever byte came after its own NUL: an empty next line leaves `T[` as it was.
- **A line starting with `@`, `^`, `]`, `>` or `)`**, or with `#` followed by nothing, `:`, `S` or `s`, is a **marker line**, and the reader marks the chart as having them. A `#` marker line is emptied; so is a `)` line unless the line before was a `)` line too. The other marker lines keep their text, which the program then treats as markers: in the samples `@at` showed as ` at`, `^c` as nothing, and a `]` line's field disappeared.
- The reader tests whether line 0 starts with byte `0xED`, to empty all twelve lines, but compares the byte sign-extended, so the test never matches and `0xED` lines are kept.

Text is in the OEM code page: the program converts it with `OemToCharA`, so `82` is é and `9C` is £.

## Importing

What the 1995 build makes of a file:

- **The tree** comes from the manager ids, one group per manager.
- **The templates** come from the items under [fields shown](#the-header-items), and each box uses one of them as its kind and fields 9 and 17 choose. A field no template shows is dropped 🟡 unless a record fills it, and the rest are renumbered.
- **Then every import is converted** as a chart from another edition is ([versions](versions.md#opening-a-chart-from-another-edition)). The program says it has to "Change the arrangement of fields in boxes" and remakes the boxes from its own template 0 with four fields, named Name, Title, Comment 1 and Comment 2. Only the text of fields the boxes show survives, so a file whose items show no fields comes in with empty boxes. The conversion also removes hidden boxes, puts the box gaps back to 22, 22, 22 and 14, drops an underline, and makes a staggered row a plain row.
- **The title's three lines** become one text in a title part, separated by carriage returns: `Company\rOrganization\r1995`.

## Reading

- Split the file at NULs and decode each string as code page 437. Count items from 3, and remember that version 300 skips some.
- After item `0xBF` (`0xAD` in version 300), skip strings up to an empty one before the records.
- Read numbers as `atoi` does, so `7x` is 7 and `x9` is 0.
- A reader that wants the chart the program would show should apply the [text line](#text-lines) rules and the [import](#importing) steps; one that wants what the file says should keep the lines as they are, as the C# reader does.

## Versions

| Version | Differences |
|---|---|
| 300 | No items `0x6A`–`0x7A` or `0xAE`–`0xBF`: after item `0x69` the next string is item `0x7B`, and the header ends after item `0xAD`. So a version 300 file has no field names for fields 0–11, no title lines in part 1, no paper size or orientation and no font styles. |
| 400 | All items. |
| 499 | All items; item `0x55` is read as well. |

## Evidence

The `.ORG` reader is the `IOP*` routines ([program](../reverse-engineering/program.md#opening)), installed by `0x4BF56D`. Experiments are in `Harness/tests/test_findings.py` (`-k org_`); `orgharness.orgfile` builds the files.

- **Header.** `IOPInit` (`0x485922`) reads 8 bytes, splits them at `0x4852E0` and compares the parts with `lstrcmpiA` against `ORG` (`0x53184C`), `300` (`0x531850`), `499` (`0x531854`, `0x531858`) and `400` (`0x53185C`). Version 300 sets `0x53183C`. It then reads the rest of the file into a buffer of at most 32000 bytes (`0x7D00`), re-reading as it goes. Tried: 299, 301, 399, 401, 450, 498, 500 and `abc` refused; `org` and `Org` read.
- **Items.** The item counter is `[ebp-0x40]`. Items 4 to `0xAD` go through the jump table whose index is at `0x486912` and targets at `0x486872`; the default case `0x48683C` ignores the item. Item `0x69` sets the counter to `0x7A` and item `0xAD` to `0xBF` when `0x53183C` is set. Field names are copied by `0x485699`, which skips `<` and `>`. Item `0x6C` goes through the paper table at `0x485720` into the chart window's page size (DEVMODE paper sizes 1, 5, 9, 13, 39, 3, 24, 25, 26). Items `0x9B`–`0xA0` (`0x48682D`) set a scratch local. Items 4 and `0x75`–`0x7A` are stored at state offsets `0x74` and `0xD4`–`0xE8`, which nothing reads. Item `0x4C` is stored at `0x78` and copied into the title's settings at `0x485E4B`.
- **Settings by sweep.** Every item 3–`0xBF` but the title parts, and every record field 3–21, with values 1, 2 and 3, imported with the conversion skipped (its call at `0x4B3E11` patched out) and every record of the saved chart compared with a baseline's. Only the items and fields this page gives a meaning changed anything.
- **Alignment and labels.** Item `0x28` sets `0x52C3D8` (0 → 0, 2 → 2, else 6), which `IOPGetRec` gives each text field (`0x4881F4`); item `0x48` sets `0x52C3E0` for the amounts (not 0 → 2, else `0x52C3D8`). Items `0x49` and `0x47` set state `0x1C` bit `0x200` and state `0x28` bit `0x2000`, which `IOPLayout` passes to the template builder for the text and the amount lines. Measured: text-style properties 7 and 5 on the imported texts.
- **Group styles.** `0x52C3DC` holds item `0x0F` or `0x74`; field 12 goes to the chart's `+0x9A` when field 13 is set (`0x4887FB`). Measured: codes 1–6 give layout styles 1, 5, 6, 2, 3, 4; codes 7–15 the pairs in the table; 16–19 crash with a null read.
- **Box styles.** Item `0x22` sets `0x52C3D4`; the style switch for 2–7 sets the chart's `+0x48`–`+0x5C`, `+0x86`, `+0x92` and `+0x96`. Measured with field 8 set: 3 and 4 give the same saved chart.
- **Font styles.** `0x48676A` splits item `0x70` into state offsets `0x68`, `0x6C` and `0x70`, and `0x4853DF` maps 2 to 4 and 3 to 2. `IOPGetRec` gives field 0 the first, field 1 the second and other fields the third (`0x48816A`).
- **Amounts.** Items `0x35`–`0x3A` set state `0x28` bits `0x80 << i`, `0x3B`–`0x40` state `0xEC`–`0x100`, `0x41`–`0x46` bits `2 << i` (value 2 cleared, 2 and 3 raise message `0x4B` through `0x49C6F9`), `0x4B` bit 1. The amounts are formatted by `0x486DC7`.
- **Records.** `IOPGetRec` (`0x4873B8`) reads fields 1–17 with `atoi` (`0x52308F`) through the switch at `0x4878F0`, the lines into 62-byte slots, and converts each with `OemToCharA` when the chart's `+0xCA` is set (`0x48814F`). `IOPBuildTree` (`0x489243`) matches managers by formatting ids with `%d` and comparing with `lstrcmpiA`, and deletes unused fields (`0x4D992F`).
- **Text lines.** The `0xED` test is at `0x487C3E`: `movsx eax, byte` then `cmp eax, 0xED`. The marker tests are `0x487CAA`–`0x487DC4`; `0x531840` remembers a `)` line. The join is at `0x487EAF`: it copies with `0x522244` to the `[` and writes the NUL at `0x487F47`, one byte late.
- **Field 6.** Drawn: with field 6 = 0, 3, 4 or 9 the box's drop isn't drawn; with 1 it is, solid; with 2 dotted (`Org/LineStyles`).
- **Templates.** `IOPLayout` (`0x48A1E0`) builds the templates with `0x4898C8` from state `0x1C` (fields 0–5 and bits `0x40`–`0x200` from items `0x29`, `0x2A`, `0x2B`, `0x49`), `0x20`, `0x24` and `0x28` (amounts, and bit `0x2000` from item `0x47`).
- **Conversion.** `OEMOpenChart` calls the conversion `0x49A311` after every import, from `0x4B3E11`. It reports "Change the arrangement of fields in boxes" (string `0x2CF4`) and remakes the boxes through `0x4991B0`. The samples show the losses: `Org/HiddenBox` has no hidden box, `Org/GroupStyle1` a plain row, `Org/FontStyles` no underline, and gaps imported as 11 are saved as 22.
- **Title parts.** Text in items `0x7F`–`0x8E` loops in `GetTextExtentPointA` (`0x4E8289`, `0x4F32CD`) under `0x4D3558`.
