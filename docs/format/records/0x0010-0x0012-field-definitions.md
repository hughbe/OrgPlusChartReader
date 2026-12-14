# `0x0010` FieldCount, `0x0011` FieldIndex, `0x0012` FieldKind

The chart's **fields**: the named slots every box has text in. A chart from Microsoft's edition has four, labelled Name, Title, Comment 1 and Comment 2.

| | `0x0010` FieldCount | `0x0011` FieldIndex | `0x0012` FieldKind |
|---|---|---|---|
| Length | 2 | 2 | 2 |
| Found in | `0x4005` | `0x4008` (definitions and box text) | `0x4008` (definitions only) |
| C# | `BoxTextPartCountRecord` | `BoxTextPartIndexRecord` | `BoxTextPartTypeRecord` |

## Layout

Each is a single `u16`.

| Record | Value |
|---|---|
| `0x0010` | the number of fields defined in the `0x4008` section that follows |
| `0x0011` | a field's zero-based index |
| `0x0012` | the field's kind, which the program calls its label type |

## A field definition

The global `0x4008` section, inside `0x4005`, defines each field in turn:

```
0x0011  FieldIndex
0x0012  FieldKind
0x0060  Text             the field's label: "Name", "Title", "Comment 1", "Comment 2"
[picture records]        for a Picture field
[field extras]           for an amount field: 0x0071, 0x0013
```

The three records must come in that order for each field, or the file is refused: "The global field name section of the file could not be read."

In a box's own `0x4008` section, `0x0011` introduces that box's text for the field. See [the structure](../structure.md#one-box).

## Field kinds

The program lists the four kinds in an error message: "You cannot match up labels with different types (Text, Names, Amounts and Pictures)."

| Value | Kind | |
|---|---|---|
| 1 | Name | The field has a [name format](../name-formats.md). |
| 2 | Text | An ordinary text field. |
| 3 | Amount | A numeric field, with a number format and a part in calculations. Org Plus only. |
| 4 | Picture | The field holds a [picture](../pictures.md). Only a field of this kind may carry picture records. |
| 6 | Link | OrgPlus 4: the field's text is a link's title, and a [`0x009D`](0x009d-0x009e-link.md) after it says where the link leads. |

## Reading

- The definitions reader handles `0x0011`, `0x0012`, `0x0060` and `0x0080`, and skips everything else.
- **A kind other than 1–4 is read as 2**, a text field, with no message. So OrgPlus 4's link fields open as text fields showing their titles.
- A field with an index of 30 or more is dropped. A label is cut to 255 characters.
- **Amount fields become text fields.** When the reader meets kind 3 it changes it to 2, and remembers to tell the user "Change your amount fields to text fields". The field keeps its text in every box but loses its number format, formula and stored values, because the records that hold them are never read ([`0x0071`](0x0071-number-format.md), [`0x0013`](0x0013-formula.md), [`0x0070`](0x0070-numeric-value.md), [`0x0099`](0x0099-field-flags.md)).

### The Name field's companion

After the definitions are read, each Name field is given a spare field slot, one whose index has no definition, as a **companion**.

- A Name field that can't get one is turned back into a Text field.
- If the file has no Name field at all, its first Text field is made a Name field in the same way.
- The companion holds the **formatted** name. Each time the box is measured, the name formatter's output is laid out into the companion, and that is what the box draws.
- The Name field's own slot keeps the name as it was typed. That is what is saved. The companion isn't saved.

## Versions

| File | Fields |
|---|---|
| charts from the 1995 and later builds | 4: Name, Title, Comment 1, Comment 2 |
| `Samples/OPS/3DGOLD.OPS` | 2: Name, Title |
| Org Plus | up to 30, of all four kinds |
| OrgPlus 4 | up to 30, of kinds 1, 2, 4 and 6 in its samples: Name; Title, Phone, Org Unit and others; Photo; E-mail and links |

When the program opens a chart from another edition it keeps only four fields ("Exclude some of the fields in your chart"; [which four](../versions.md#the-four-fields-kept)) and drops picture fields ("Exclude pictures in boxes"). Microsoft's edition has no amount fields in any file it opens.

## Evidence

- The companion slot: the box-measuring routine is at `0x440DAD` and the routine that lays the formatted name into the companion at `0x441B1E`. Traced on "Ludwig van Beethoven" (20 characters in its own slot) with name formats 2, 4, 7 and 15: the companion held 20, 16, 13 and 21 characters, the lengths of the names drawn.
- Kinds 5, 6 and 7 are saved as 2, and the chart opens and saves without a message: `test_unknown_field_kinds_are_read_as_text`.
- OrgPlus 4's kinds are from its 46 sample charts and styles; kind 6 is the one its link records follow ([`0x009D`](0x009d-0x009e-link.md)).
