# `0x0023` BoxTemplate

A small byte-code program that lays out a box's fields line by line. The program calls it a "label setup". Boxes refer to one by id.

| | |
|---|---|
| Length | variable |
| Found in | `0x400A` (every template in use), and once in `0x4003` (the template for new boxes) |
| Required | at least one in `0x400A`: "No label setup list was found." |
| C# | `BoxTemplateRecord` |

## Layout

| Offset | Type | Field | |
|---|---|---|---|
| 0 | u16 | **template id** | A bitmask of the fields shown: `0x01` is Name only, `0x0F` all four. Id 0 lists every field: the **master template**. |
| 2 | u16[4] | **insets**: top, left, bottom, right | The space between the box's edge and its text, in view units. 8 in charts, 4 in the style file. |
| 10 | u8[] | layout program | opcodes, ending with `00` |

A box names its template at [`0x0051`](0x0051-box.md) offset 32. Every id a box uses appears in `0x400A`.

## Opcodes

| Opcode | Operand | Meaning |
|---|---|---|
| `00` | – | end of the program |
| `01` | u8 | place a field. The operand is the field index, or `0xFF` for none. |
| `02` | u8 | a **vertical line** inside the box, to the right of the field just placed. `02 01` keeps it inside the insets; `02 00` runs it the full height to the border. |
| `03` | u8 | a **horizontal line** inside the box, under the row of the field just placed. `03 01` keeps it inside the insets; `03 00` runs it the full width to the border, following a rounded or cut corner. |
| `04` | – | the first section marker |
| `05` | – | the second section marker |
| `06` | – | end of a line |
| `07`, `08` | – | accepted and ignored |
| `09` | – | the field just placed is **hidden**: it stays in the template but isn't shown |

The writer emits a field's opcodes in the order `01`, `09`, `02`, `03`, and writes `0xFF` as the index of a field that no longer exists.

### Example

```
04 01 00 06 01 01 06 01 02 06 01 03 06 00
```

A marker, field 0, end of line, field 1, end of line, field 2, end of line, field 3, end of line, end. Four lines of one field each: the default template.

## The two markers

The markers split the lines into three sections: the lines before `04`, the lines between the markers, and the lines from `05` on.

- Text lists, stacked boxes and boxes enclosing a group draw only the middle section ([lists and stacks](../../rendering/lists-and-stacks.md)).
- Every other box draws its border round the middle section only, and stands the first section above it and the last below ([lines outside the markers](../../rendering/text.md#lines-outside-the-markers)).
- The program's text export uses the first and last sections to find which fields hold a box's name and title. If they are empty, as in every sample (`04` is on line 0 and there is no `05`), it matches the field labels "Name" and "Title" instead.

## Lines inside boxes

Opcodes `02` and `03` are the lines Org Plus can draw between a box's fields. Microsoft's edition has no command for them but [draws them](../../rendering/drawing.md#lines-inside-boxes) when a file has them: a line under a row, except the frame's last when the frame has more than one, and, when every row in the frame holds the same number of fields, more than one, a line down the box after a field. When it saves a chart, it drops the ones it doesn't draw from its templates: a line under the last row of a frame of several, and lines after fields when the frame's rows hold different numbers of fields.

## Hidden fields

Opcode `09` keeps a field's data in the box without displaying it. A row whose fields are all hidden takes no space. When the program has to shrink an oversized chart it offers to "Hide all but the first text field (the information will be retained but not displayed)".

## Reading

- The reader ignores the canvas-level copy. It is the template given to new boxes, and is a copy of one in `0x400A`.
- At most 30 lines, and 30 fields placed.
- The reader builds a Windows `RECT` (left, top, right, bottom) from offsets 4, 2, 8 and 6.

## Versions

| | Microsoft's edition | Org Plus |
|---|---|---|
| lines inside boxes (`02`, `03`) | drawn, but no command makes them | supported |
| hidden fields (`09`) | honoured | supported |
| several fields on a line | drawn, but no command makes them | supported |
| insets | 8 | 4 in `3DGOLD.OPS` |

When the program opens a chart from another edition:

- every box gets template 0 ("Change the arrangement of fields in boxes");
- if any template has a field with an `02` or `03` setting, it reports "Remove lines inside boxes";
- every template's four insets become 8, with no message. A chart Microsoft's edition wrote keeps its insets.

## Evidence

- The parser turns each field placed into a 20-byte entry: kind, `03` setting, `02` setting, field index, flags. `02` stores its setting on the field entry (1 for operand 1, 2 for operand 0) and changes the entry's kind to 4. `03` stores its setting the same way but changes the kind of the current line to 4. `09` sets the entry's flag `0x01`.
- The routine that builds the template the program actually lays out (`0x42AA07`) leaves out any row whose fields are all flagged. The routine that lists a template's fields skips flagged ones.
- The text export also counts the fields whose `03` setting isn't zero.
- Insets on conversion: measured with insets of 4, 12 and 20 on `Layout/OneBox.opx` and `Lots.opx` with the writer id set to 2, and on `OPS/3DGOLD.OPS`.
- Every sample's templates decode completely with these opcodes.
- Saving drops undrawn lines: the recipes of `Generated/Text/LinesInsideHorizontalLast`, `LinesInsideHorizontalLastFull` and `LinesInsideVerticalUneven` put `03` under the last row and `02` after the first of a row of two over a row of one; the saved templates have neither.
