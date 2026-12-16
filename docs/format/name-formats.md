# Name formats

A Name field can show a name differently from how it was typed: "John Quincy Public, Jr." as "Public, J. Q., Jr.", say. The format is [text-style](records/0x0061-text-style.md) property `0x08`, a number from 1 to 28.

**The file stores the name as typed.** The format is applied each time the box is laid out, so a reader that displays boxes has to apply it too.

The program has no names for the formats. The descriptions here say what each produces, and every example is what the program draws.

## Where the format is kept

In Microsoft's edition the name format is chart-wide.

- It is written in the canvas default text style: property `0x08` of the `0x4010` section in `0x4003`.
- Every other text style gets an explicit property `0x08` of 0.

So only Name fields inherit the format. Which field is the Name field doesn't depend on the stored field kind: if no field is a Name field, the first Text field becomes one ([field definitions](records/0x0010-0x0012-field-definitions.md#the-name-fields-companion)).

## The formats

| Format | With the last name in capitals | Parts | "John Quincy Public, Jr." becomes |
|---|---|---|---|
| 1 | 8 | First Middle Last Suffix | John Quincy Public, Jr. |
| 2 | 9 | First, middle initial, Last, Suffix | John Q. Public, Jr. |
| 3 | 10 | First Last Suffix | John Public, Jr. |
| 4 | 11 | first initial, middle initial, Last, Suffix | J. Q. Public, Jr. |
| 5 | 12 | first initial, Last, Suffix | J. Public, Jr. |
| 6 | 13 | unchanged (13 only capitalises the last name) | John Quincy Public, Jr. |
| 7 | 14 | Last | Public |
| 15 | 22 | Last, First Middle Suffix | Public, John Quincy, Jr. |
| 16 | 23 | Last, First, middle initial, Suffix | Public, John Q., Jr. |
| 17 | 24 | Last, First Suffix | Public, John, Jr. |
| 18 | 25 | Last, first initial, middle initial, Suffix | Public, J. Q., Jr. |
| 19 | 26 | Last, first initial, Suffix | Public, J., Jr. |
| 20 | 27 | Last Suffix | Public, Jr. |
| 21 | 28 | Last (the same code as 7) | Public |

Formats 8–14 and 22–28 are 1–7 and 15–21 with the last name in capitals.

## Step 1: split the name

The formatter splits the first 261 characters of the text. Any more stay as typed, in front of the rebuilt name.

The text before the first comma is split into **words** at spaces, and at most 25 are counted. A backslash starts a group that ends at the next backslash: spaces inside it don't split words, and a word starts after each backslash.

| Part | What it is |
|---|---|
| **suffix** | everything from the comma on, comma included; or a trailing word made only of `I` and `V`, in either case (II, III, IV), with the end or the comma straight after it, and the rest from there |
| **last name** | the final word, together with any particle in front of it, to the comma or the suffix; a backslash at its end is left out |
| **first name** | the first word before the last name, up to a space, comma or backslash |
| **middle** | the rest before the last name, from one character after the first word, up to a backslash |

A name already typed as "Last, First Middle", with one word before the comma, is read that way round. The first name and middle are then the next 40 characters after the comma, at most.

### Particles

Letters are compared without regard to case. A particle is followed by a space, except "St.", which may be followed by anything.

| Kind | Particles |
|---|---|
| single word | D', D/, Da, Dal, De, Del, Dela, Delos, Des, Den, Di, Du, La, Le, Los, O', Mc, Mac, St, St., San, Santa, Saint, Van, Von, and Van or Von joined to De, Den or Der (Vander) |
| two words | "de la", "de los", and "van" or "von" followed by "de", "den" or "der" |

Del, Mac, Santa and Van count only when the name has three or more words. So "Van Gogh" is first name Van and last name Gogh, while "Vincent Van Gogh" is Vincent and Van Gogh.

A two-word name that starts with one of the other particles, such as "De Niro" or "Von Trapp", is all last name with no first name.

### Backslashes

The word rule makes backslashes group words, but not simply. With format 15:

| Typed | Shown | |
|---|---|---|
| `Mary \Ann Lee\` | Ann Lee, Mary | the group is the last name |
| `Mary\Ann Lee` | Ann Lee, Mary | the group runs from the backslash to the end |
| `Mary\Ann\ Lee` | Lee, Mary | "Ann" is lost: the first name stops at the backslash |
| `\Mary Ann\ Lee` | Lee | everything in the group is lost |
| `\Mary Ann Lee` | Mary Ann Lee | unchanged by every format |
| `Mary \van Dyke\ Jones` | van Dyke\ Jones, Mary | a backslash is left in |

A group works reliably only as the last name, closed at the end of the text.

## Step 2: rebuild it

Each format lists the parts in its order. A space goes after a part when a later part with text follows, but not before one that starts with a comma, such as a suffix with a comma. A format can also:

- put a comma after a part: formats 15 to 28 put one after the last name;
- reduce a part to its first letter followed by `.`: the first name in formats 4, 5, 18 and 19 (and 11, 12, 25, 26). No comma follows an initial;
- reduce a part to an initial **only if it starts with a capital letter**, and drop it if it doesn't: the middle in formats 2, 4, 16 and 18 (and 9, 11, 23, 25).

The middle name is one part however many words it has: "Ann Juan Dios Gomez" becomes "Ann J. Gomez", and "Ann juan Dios Gomez" becomes "Ann Gomez".

**Letters.** An initial is the part's first letter, the characters before it skipped: "1st 2nd 3rd" becomes "s. 3rd" in format 4. The letters are A to Z, a to z, and these from `0x80`: `A4`, `AC`, `AE`, `B0`–`B2`, `B4`, `B6`, `B8`–`BA`, `BE`, `BF`, `C5`, `D5`, `D6`, `D9`–`DD`, `DF`–`E2`, `E7`, `EB`, `EC`, `F7`, `F8`, `FA`. So "Élodie Durand" becomes "l. Durand" and "Øyvind Ølstad" "y. Ølstad". A capital is what Windows' `IsCharUpper` says is one.

**Capitals.** The formats with the last name in capitals change only a to z: "Müller" becomes "MüLLER".

**Formatting.** Each part keeps its text's [runs](records/0x0061-text-style.md): a bold word stays bold. A comma, space or period takes the run of the character before it. Neighbouring runs of one format are then merged.

## More examples

| Typed | Format 2 | Format 7 | Format 18 |
|---|---|---|---|
| Ludwig van Beethoven | Ludwig van Beethoven | van Beethoven | van Beethoven, L. |
| Maria de la Cruz | Maria de la Cruz | de la Cruz | de la Cruz, M. |
| Hans von der Heide | Hans von der Heide | von der Heide | von der Heide, H. |
| Patrick O'Brien | Patrick O'Brien | O'Brien | O'Brien, P. |
| Mary Ann McCarthy | Mary A. McCarthy | McCarthy | McCarthy, M. A. |
| John Paul Jones III | John P. Jones III | Jones | Jones, J. P. III |
| Smith, John Robert | John R. Smith | Smith | Smith, J. R. |
| Ron St. John | Ron St. John | St. John | St. John, R. |
| Cher | Cher | Cher | Cher |

## How the program rebuilds a name

The formatter edits the text in the box's [text control](../rendering/text-control.md). For each part it selects the part, reads the selection, and inserts it at the end of the text; it inserts each comma, space and period at the end too. Last, it deletes the typed text it split, from the start. A part's position is in the text as it has grown so far.

The box measure takes a format above 28 as none, and format 6 changes nothing.

### Slips

- **A middle after a comma.** The middle is taken to start one character after the first word, as if a space ended the word. When a comma ends it, the middle runs one character past the name, onto what the formatter has already added: "A, B, C" becomes "B  CB A" in format 1, and "II, Jr." becomes "II  Jr.I".
- **A first word longer than 40 characters after the comma** leaves the middle a negative length. Formats 1, 8, 15 and 22 copy it whole, which crashes the program. So does a Roman numeral with only spaces before it, such as "  V". The C# formatter leaves such a middle out.
- **A Roman numeral alone** is the suffix of nothing: "III" is a first name with no last name, so format 7 shows nothing.

## Versions

When the program opens a chart from another edition it reports "Exclude name-formatting of your fields".

🟡 In Org Plus the format is probably set field by field: the exported `_PGTextAtt` sets it on a field, and a box's text takes its format from its field definition.

## Evidence

- The box-sizing routine at `0x440DAD` passes the text through the name formatter at `0x444E40` each time the box is laid out. The formatter appends the rebuilt parts after the typed text and then deletes the typed text.
- The steps come from the formatter's code. The examples are what the program draws in a box with that format, and `Harness/tests/test_findings.py` reruns them.
- The routines: `0x444E40` copies the text (`0x105` characters at most), capitalises the last name with the C runtime's `toupper` (`0x522450`, in the C locale: `0x534918` is 0) and picks each format's parts; `0x444283` splits the words (at most `0x19`) and finds the last name, with `0x443AC0` for a Roman numeral, `0x443B4C` for two-word particles and `0x443D1C` for one-word particles; `0x44448F` cuts the four parts, the first name after a comma at `0x28` characters. `0x444CF5` adds the parts in order through `0x44486D`, and deletes the copy with message `0x47A`. The separators are the strings at `0x531160` (","), `0x531164` (" ") and `0x531168` (".").
- The letters: `0x44486D` takes a character as a letter when its class in the table at `0x531170` is at least the value at `0x531274`, `0x115`, the class of A. The table is read with a signed character, so a character from `0x80` reads the 512 bytes before it. Of those, `D8`–`EC` are values the program writes as it runs; the list is what the harness has there after a chart is opened (`D8` is 22, not a letter).
- The measure sets a format above `0x1C` or below 0 to 0 before it calls the formatter (`0x440DAD`).
- The crash: with format 1, "  V" selects from 4 back to 3, and reading that selection (message `0x471`) reads `0x24000000` at `0x522272`.
- `Harness/orgharness/textcontrol.py --names` opens a chart for each format of a box for each of 91 names (the particles, backslash groups, suffixes, commas, spaces, initials that aren't capitals or letters, runs, and a name longer than 261 characters) and records the formatter's messages; `TextControlTests` replays the 2,568 sequences on the C# formatter and compares each result byte for byte. The samples `Generated/Text/NameFormat*` and `FieldLabelsNameFormat` are names the program formatted and saved, `NameFormatRuns*` with runs.
