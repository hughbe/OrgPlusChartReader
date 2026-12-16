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

### Compiling

When it opens a chart, the program compiles each template in `0x400A` into a list of fields and a list of lines, which the [box measure](../../rendering/box-size.md) works from. The C# `TemplateLayout.Compile` does the same.

- Each `01` adds a field. Its operand is read as a signed byte, so `0xFF` is -1 (none) and `0x80` to `0xFE` are negative too. When another field follows on the same line, the field's gap is 1.
- `02` and `03` act on the last field placed; an operand other than 0 or 1 is ignored, as are both before any field. `02` gives the field a gap of 4. `03` puts a room of 4 under the line the field is on, or under the line before when no field has been placed on the current one yet.
- `06` ends a line. Fields placed after the last `06` are kept but belong to no line. `04` and `05` mark the line about to start; with no `05` the frame runs to the last line.
- `09` hides the last field placed (flag `0x01`). `07`, `08` and unknown opcodes are skipped.
- Compiling stops at `00`, at the 30th field or the 30th line, or at the record's length counted from after its 10-byte header. A program with no `00` therefore runs past the record into the bytes an earlier, longer record left in the program's read buffer: in `0x400A`, the template before it.
- The gaps are then set as [lines inside boxes](../../rendering/drawing.md#lines-inside-boxes) and [several fields on a line](../../rendering/text.md#several-fields-on-a-line) describe. Outside the frame each line's first field gets a gap of 1 and the field after it 0. The program counts from the line's first field without checking where the line ends, so past the last field it writes into the line list (the [overwritten room](../../rendering/drawing.md#lines-inside-boxes)).

### The copy without picture fields

When a template places a field whose [definition](0x0010-0x0012-field-definitions.md) is a picture, the program also keeps a copy of it, class `0x68`, which a box marked by [`0x0087`](0x0087-picture-box.md) is laid out with. The copy has the picture fields' places emptied, and then the empty places taken out:

- Above or below the frame, an empty place goes only when it starts its line and the next place is empty too; both go. Above the frame, each such pair moves the frame's first line up by one, whether or not its line stays.
- In the frame, every empty place goes, except one when nothing in the frame shows: the first empty place that isn't hidden is kept, so that the frame keeps a line. In this test the program compares the line's number with the number of the field the frame ends at.
- A line left with no place goes. One in or above the frame moves the frame's end up by one.
- Each line's room is 4 when its first field has a line under it, else 0. A `03` on a later field of the line no longer gives the line its room.
- The gaps are then set again, as for the template.

The program crashes opening a chart in two cases, after which it can't open the chart at all:

- the copy keeps no line but its frame starts below line 0. Setting the gaps then reads line 0 from the start of the copy's block, which holds the program's own record of the object, and writes to a field millions of entries away;
- the template places a field numbered 31 or more. The field definitions keep 31 slots, so the program reads the field's slot from the first field's object. 🟡 When that offset points far outside the definitions, past the 64 MB of heap the harness maps, the read fails. Nearer, it reads other memory and finds no picture. Where the line falls depends on where the block lies.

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

- The compiler is `0x49424E`, called for each record of `0x400A` by `0x48D15F`. It turns each field placed into a 20-byte entry: gap, `03` setting, `02` setting, field index, flags. `02` stores its setting on the field entry (1 for operand 1, 2 for operand 0) and sets the entry's gap to 4. `03` stores its setting the same way and sets the room of the current line, or the line before, to 4. `09` sets the entry's flag `0x01`. Lines are 24-byte entries: room, first field, count, and the height, ascent and gaps the measure fills in (left as whatever was on the compiler's stack). The block has a 0x3C-byte header: the insets at `+0x14`, the frame's lines at `+0x24` and `+0x28`, the counts at `+0x2C` and `+0x30` and the offsets of the fields and lines at `+0x34` and `+0x38`. `0x42A3A3` and `0x42B30C` store the fields and lines; `0x42A5D6` sets the gaps, twice.
- The copy without picture fields: `0x42B674` copies the template to class `0x68` when `0x42B57D` finds a placed field of internal type 1 in the field definitions (object 100, `0x67`), empties those places and rebuilds the copy with `0x42AA07`. The routine that lists a template's fields skips hidden ones.
- `Data/templates.json.gz` (`python -m orgharness.templates`) holds 4,719 templates the program compiled: every template in the samples and in 1,000 charts of random templates (`python -m orgharness.templates fuzz`), with those from the corpus and 4,000 more random charts that take a branch the others don't. 1,605 have a copy without pictures. `TemplateTests` compiles each and compares the blocks; in 36 the program crashed making the copy (a bad-memory write at `0x42A684`, or a read through a slot read from the text "Name"). Reading past the end of a block finds what it held before it shrank, and in the harness 0 beyond that.
- A template with no end: `Generated/Text/FieldLabelsShadow` with template 1's `00` cut off compiles as four lines, the rest of template 0 (`test_a_template_with_no_end_reads_on_into_the_template_before`).
- The text export also counts the fields whose `03` setting isn't zero.
- Insets on conversion: measured with insets of 4, 12 and 20 on `Layout/OneBox.opx` and `Lots.opx` with the writer id set to 2, and on `OPS/3DGOLD.OPS`.
- Every sample's templates decode completely with these opcodes.
- Saving drops undrawn lines: the recipes of `Generated/Text/LinesInsideHorizontalLast`, `LinesInsideHorizontalLastFull` and `LinesInsideVerticalUneven` put `03` under the last row and `02` after the first of a row of two over a row of one; the saved templates have neither.
