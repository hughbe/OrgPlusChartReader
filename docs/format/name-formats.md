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

The text before the first comma is split into words at spaces.

| Part | What it is |
|---|---|
| **suffix** | everything from the comma on, comma included; or a trailing word made only of `I` and `V` (II, III, IV) |
| **last name** | the final word, together with any particle in front of it |
| **first name** | the first word before the last name |
| **middle** | any words between them |

A name already typed as "Last, First Middle", with one word before the comma, is read that way round.

### Particles

Letters are compared without regard to case.

| Kind | Particles |
|---|---|
| single word | D', Da, Dal, De, Del, Dela, Delos, Des, Den, Di, Du, La, Le, Los, O', Mc, Mac, St, St., San, Santa, Saint, Van, Von |
| two words | "de la", "de los", and "van" or "von" followed by "de", "den" or "der" |

Del, Mac, Santa and Van count only when the name has three or more words. So "Van Gogh" is first name Van and last name Gogh, while "Vincent Van Gogh" is Vincent and Van Gogh.

A two-word name that starts with one of the other particles, such as "De Niro" or "Von Trapp", is all last name with no first name.

### Backslashes

A backslash groups words, but not simply. With format 15:

| Typed | Shown | |
|---|---|---|
| `Mary \Ann Lee\` | Ann Lee, Mary | the group is the last name |
| `Mary\Ann Lee` | Ann Lee, Mary | the group runs from the backslash to the end |
| `Mary\Ann\ Lee` | Lee, Mary | "Ann" is lost |
| `\Mary Ann\ Lee` | Lee | everything in the group is lost |
| `\Mary Ann Lee` | Mary Ann Lee | unchanged by every format |
| `Mary \van Dyke\ Jones` | van Dyke\ Jones, Mary | a backslash is left in |

A group works reliably only as the last name, closed at the end of the text.

## Step 2: rebuild it

Each format lists the parts in its order. A space goes between parts, but not before one that starts with a comma, such as a suffix with a comma. A format can also:

- put a comma after a part;
- reduce a part to its first letter followed by `.`;
- reduce a part to an initial **only if it starts with a capital letter**, and drop it if it doesn't.

The middle name is one part however many words it has: "Ann Juan Dios Gomez" becomes "Ann J. Gomez", and "Ann juan Dios Gomez" becomes "Ann Gomez".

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

## Versions

When the program opens a chart from another edition it reports "Exclude name-formatting of your fields".

🟡 In Org Plus the format is probably set field by field: the exported `_PGTextAtt` sets it on a field, and a box's text takes its format from its field definition.

## Evidence

- The box-sizing routine at `0x440DAD` passes the text through the name formatter at `0x444E40` each time the box is laid out. The formatter appends the rebuilt parts after the typed text and then deletes the typed text.
- The steps come from the formatter's code. The examples are what the program draws in a box with that format, and `Harness/tests/test_findings.py` reruns them.
