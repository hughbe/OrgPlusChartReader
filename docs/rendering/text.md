# Text

How text is measured and drawn. Box sizes follow from text sizes, so a renderer has to reproduce the program's numbers exactly.

## Fonts

The program asks Windows GDI for a font with `CreateFont` and a height of −2 × the point size. So the em is twice the point size in view units.

It measures text with GDI, and a renderer has to produce GDI's numbers from the font file:

| Measure | From the TrueType file |
|---|---|
| ascent | `usWinAscent × em / unitsPerEm`, rounded to the nearest integer, halves to even |
| descent | `usWinDescent × em / unitsPerEm`, rounded the same way, on its own |
| cell height (`tmHeight`) | ascent + descent |
| a character's width | its advance width × em / unitsPerEm, rounded |
| a string's width | the sum of its characters' widths |

Characters are looked up by their Windows-1252 byte.

The cell height is 31 for 14 point Arial, 16 at 6 points and 163 at 72.

### Faces

When the file is read, each face name in the [font table](../format/records/0x0025-0x009c-fonts.md) is looked up in the program's list of installed fonts, which holds the system's font families in the order the system lists them. The place it finds goes in the document's face map, under the font's index. The lookup tries, in turn:

1. the name and character set, when the `0x009C` before the name gives the same index;
2. the name alone. Names are compared as `lstrcmpi` compares them, ignoring case;
3. the program's aliases for faces of other systems: Times is looked up as Times New Roman, Helvetica as Arial, N Helvetica Narrow as Arial Narrow, Avant Garde as Century Gothic, Palatino as Book Antigua, Bookman as Bookman Old Style, New Century Schlbk as Century Schoolbook, Zapf Chancery as Monotype Corsiva and Zapf Dingbats as Monotype Sorts. The program copies the new name over the record in its read buffer. A [template](../format/records/0x0023-box-template.md#compiling) read after it with no end to its program reads on into the new name;
4. the last installed font in the list of the wanted character set: the symbol set for Symbol, Zapf Dingbats, Fences, MT Extra, mobile and cairo, and ANSI for every other face. The program also wants a family for each alias, but it tests the family against bits that no family sets, so the family never decides.

Which face replaces a missing one depends on the machine. With the harness's alphabetical list it is Verdana, and Wingdings for a symbol face; with the list reversed, Arial; without Verdana, Trebuchet MS. Courier, which the harness doesn't have, becomes Verdana too.

A text's font index then goes through the face map:

- an index past the end of the map is the first installed font;
- for an index the table doesn't give, the program reads a font from the bytes before the start of its font list, which aren't a font. In the harness they name a face that isn't installed, so GDI gives Arial.

- Beyond that, GDI turns a proportional face it doesn't have into Arial, and a fixed-pitch one (Courier, Fixedsys, Terminal) into Courier New.
- Bold and italic pick the matching font file, falling back to the regular one.

The harness, and the C# renderer on macOS, use the TrueType files in `/System/Library/Fonts/Supplemental`, which are the Microsoft core fonts.

## A line of text

A line in a box is as tall as the cell height of its tallest font, plus 2. That is 33 for 14 point Arial, so one to four lines are 33, 66, 99 and 132 tall.

The baseline is the tallest font's ascent below the line's top.

## Which lines a box has

The box's [template](../format/records/0x0023-box-template.md) decides. Each `06` opcode ends a line and each `01` places a field on it.

- A field flagged hidden (`09`) isn't shown, and a row whose fields are all hidden takes no space.
- Without wrapping, an empty field takes no height, but on a line of several it keeps its share ([below](#several-fields-on-a-line)); a line of nothing but empty fields takes none.
- **Trailing spaces** are dropped from a field that doesn't wrap, for its width and when it is drawn: "Box " makes the same box as "Box", and only "Box" is drawn. Leading spaces, spaces between words and a trailing tab are kept. A field of nothing but spaces still counts as text.
- **The lines come from the master template** (id 0), whatever the box's own template says. A box's own template lists only its non-empty fields. In a chart the 1995 build wrote, every box is given template 0 as the chart opens, and a chart with no template 0 is refused. A chart from another edition without a master uses the box's own.

### Several fields on a line

Each field on a line has a **gap** after it. In the frame it is 1 after a field with another after it on its line, and 0 after the last. On a line outside the frame ([below](#lines-outside-the-markers)) the gap is 1 after the first field, 0 after the second, and as in the frame after the rest. So four fields outside have gaps of 1, 0, 1 and 0.

A line of *n* fields splits the text width, between the insets, less its gaps *g*, into *n* equal shares: (width − *g*) ÷ *n*. The fields follow one another from the left inset, each a share and then its gap wide, and each is aligned within its own share. Each field has its own baseline, its own tallest font's ascent below the line's top, so a smaller field on a line with a larger one stands higher than the larger's baseline; the line is as tall as its tallest field. Outside the frame the first share starts at the box's left edge and takes in the left inset, and the last share takes in the right inset.

For the box's width, a line counts as *n* × its widest field + *g*. A line of one field counts as the field + its gap, which is 1 outside the frame.

[Lines inside the box](drawing.md#lines-inside-boxes) take room too. When every line in the frame holds the same number of fields, more than one, a field with a line after it (`02`) on any of them has a gap of 4 after it on all of them, its last field included. A line with a line under it (`03`) has 4 below it, the last included; but the box is measured for that 4 only under a line that shows text, so under an empty line it moves the lines after it down without making the box taller.

So "Name" and "Title" alone on a line make a box 151 + 16 wide, with "Title" centred in the right half. Two short fields in a box made wide by another line sit in its two halves.

**Wrapping on a line of several.** A [wrapping](#wrapping) field on a line with others wraps within its own share, between words, each of its lines aligned in the share and each a cell + 2 below the last. The field is as tall as its lines, and the line with it; the other fields stand at the line's top, and the next line comes below the tallest. For the box's width it counts, like any wrapping field, as its widest word.

## Lines outside the markers

A box's [template](../format/records/0x0023-box-template.md#the-two-markers) can hold the two markers `04` and `05`. Text lists, stacked boxes and boxes enclosing a group show only the lines between them ([lists and stacks](lists-and-stacks.md)). Every other box draws its border, fill and shape round those lines only, its **frame**, and stands the other lines outside it: those before `04` above, those from `05` on below.

**Which lines.** A marker anywhere in a line takes the whole line, and only a marker's first occurrence counts. The markers act by line, `04` first, whatever order they are written in. So a line is below the frame from `05`'s line on, otherwise in the frame from `04`'s line on (or from the first line when there is no `04`), otherwise above it. A text list, stacked box or box enclosing a group shows the same lines: all of `04`'s line, fields before the marker too, up to `05`'s line, which it doesn't show.

**`05`'s line first.** When `05` stands on an earlier line than `04`, every line is below the frame. The frame is still drawn from where `04`'s line falls down to where `05`'s does, which is above it: upside down. Its fill and border take the span between the two, the stem down from the box leaves its upper edge, which is the frame's bottom, and a line down to the box ends at its lower edge, the frame's top. A text list shows nothing, and so does a stacked box or a box enclosing a group, which the program then [draws from a top it never sets](drawing.md#lines-inside-boxes).

**Heights.** The frame holds its lines between its top and bottom insets, and counts 9 tall when it has none showing text: rows of empty fields kept only for a [line inside the box](drawing.md#lines-inside-boxes) don't count. The lines above end, and those below start, a gap from the frame's rectangle: the border's whole width, plus the room the box's shadow reserves on that side. Boxes at a level share their frames' height, not their lines outside, which each box adds above and below its own frame.

**Widths.** A line outside the frame is measured with the gaps [above](#several-fields-on-a-line): one wider than its text for a single field. It lies across the box's rectangle, without the insets or a shape's corners, aligned as if one wider, and a wrapping field on it wraps at the rectangle's width less 1. A rounded or octagonal box's corner inset is worked out from its frame alone.

**Lines between boxes** meet the frame:

- a column's line meets a box at its frame's middle, and the stem down from a box leaves its frame's bottom;
- a row of pairs or fours is met all at the highest middle of the row's boxes;
- a line down beside the parent's side (styles 2, 5 and 9 on its left, 7, 16 and 18 on its right) starts below the parent's lines under its frame when one of them shows text: counting template lines from `05`'s as 0, one an even number on for a line on the left, an odd number on for one on the right. Otherwise it starts at the frame;
- the program never clears that choice for the boxes after such a line in the same **run** of the parent's group, so their lines, a stem from the middle included, start below their own parents' lines under the frame by the same test, on the last such line's side. A row or staggered row is one run. A column or stack is a run per box; pairs and fours a run per box before their last row, which is one run; style 8 a run per two boxes, its last row one run;
- a box's groups hang from the lowest box of its run, so in pairs before the last row from the box's own lines below the frame, not its row's;
- packed beside other subtrees, a box counts down to that lowest bottom of its run, and a box in a row hung from a joining line counts from that line down, as wide as the box. So a row hung below a lower box stays clear of a box beside it at the same level that reaches below its joining line;
- a chain of assistants is linked at the middle of each whole box, frame and outside lines, and the stem from its silent position leaves the parent's frame.

**Other things follow the whole box.** An [anchored shape](shapes.md#anchored-shapes) is centred on it, frame and outside lines, and its height counts them. A box enclosing a group gives the levels above it the width it would have as an ordinary box, every line shown and framed so; it is drawn showing only its middle, and with none there as an empty box.

**Nothing between the markers.** A text list's or stacked box whose two markers are on the same line shows no lines, and the program places it from values it never sets: its bottom comes out as an address, such as 10485987. The renderer draws such a box as an empty box.

## Name formats

A Name field's text is passed through its [name format](../format/name-formats.md) before it is measured. The program measures and draws the formatted name, not the stored one. The formatter rebuilds the name in the [text control](text-control.md), each part keeping its runs.

## Style runs

A field's formatting can change part-way through ([text styles](../format/records/0x0061-text-style.md#reading-runs)). The field is measured and drawn piece by piece: each piece in its run's style, the next starting where the last ends, all on one baseline.

`Connectors/Co6.opx` draws "Other Co" in the field's font and "-Worker" in font 1 straight after it.

## Field labels

When text-style property `0x05` is set, the field definition's label and ": " are drawn at the left inset, or on a line of several fields at the start of the field's share. The text is aligned in the rest of the line or share, and a wrapping field wraps within that room, each of its lines aligned in it. The box widens to the widest label plus text, and on a line of several each share is as wide as the widest label plus text.

The label is in the font of the text's first run and drawn on the line's baseline. It has the text's shadow: the shadow is drawn as the text's is, and the label starts right of the room the shadow takes left of it, which is the offset across for a 3D shadow and for a drop or block shadow pointing left. Its width counts the shadow's offset across once for a drop or block shadow and twice for a 3D one ([the text control](text-control.md#field-labels)).

**An empty field's label is drawn below the box.** A labelled field with no text is shown, but its row has no height. Its label is drawn where the next row would start, on its own font's baseline, so the labels of empty fields at the end of a box fall below the box, one on top of another.

## Wrapping

Text-style property `0x06` is set on the field. Each field's own style section overrides the canvas default, and the samples' fields have it off.

- **Natural width.** A wrapping field adds only its **widest word** to the box's natural width, counted with the space after it, or one more for the field's last word ([a slip of the text control](text-control.md#slips-the-program-makes)). "wraps x" gives "wraps " (83); "x wraps" gives 75 + 1.
- **Then it wraps.** The text is word-wrapped to the box's final width, after the level's widths are [shared](box-size.md#shared-sizes).
- **Breaks.** The line breaks fit the words without a trailing space: "with a" (74) stays on one line in a width of 79.
- **Empty fields.** An empty wrapping field still takes a line's height.

So the same text wraps differently by its neighbours. A box alone at its level wraps one word per line. Beside a 180-wide sibling it wraps "The quick / brown fox / jumps". Beside a wide sibling it fits on one line.

Wrapping in a rounded or octagonal box has [further rules](box-size.md#wrapping-in-a-shaped-box).

## Text shadows

Text-style properties `0x0A`–`0x0E`. Unlike a box's shadow, a text shadow **changes the box's size**.

With (*h*, *v*) the horizontal and vertical offsets:

| Type code | Adds to the width | Adds to each line's height | Moves the text down |
|---|---|---|---|
| 1 drop, 2 block | *h*, if positive | \|*v*\| | by \|*v*\|, only when *v* is negative |
| 7, 8 (3D) | \|*h*\| | 2 × \|*v*\| | by \|*v*\| |

The text keeps its x: a centred line is centred in the wider box.

**Drawing.** The shadow's copies are drawn before the text. With *n* the larger of |*h*| and |*v*|, and each step's offsets truncated:

| Type code | Copies |
|---|---|
| 1 drop | one, at (*h*, *v*), in the shadow colour (property `0x0A`) |
| 2 block | *n*, copy *k* at *k*/*n* of the offsets |
| 7 | *n* stepped towards the offsets in the shadow colour, then *n* stepped away in the second colour (property `0x0B`) |
| 8 | as 7, the other way round |

## Drawing text

**Position.** The first line's top is the box's rectangle top plus the top inset. So for a box whose outline starts at 86, the first baseline is at 87 + 8 + 25 = 120.

**Alignment.** Each line is aligned between the insets as its first field's property `0x07` says: 1 centre, 2 right, anything else left. Centring takes the floor: "Name" (75 wide) in a 154-wide box starts at its left + 8 + ⌊(138 − 75) / 2⌋.

**The call.** Text is drawn with `SetTextAlign` 24 (baseline, left) at the computed x. The font is created with:

- the chart's face name, which Windows substitutes if it doesn't have it;
- a height of −2 × the point size;
- weight 700 for bold, otherwise 400;
- the italic and underline flags;
- the text colour (property `0x03`).

A line of one field is drawn as one string, its style runs one after another.

### The text painter

The box painter draws each field's text, then its label, then the field's [lines](drawing.md#lines-inside-boxes), with the origin at the field's place in the box and everything clipped to the box's rectangle. A field shown in a [name format](#name-formats) draws the formatted text. A picture field draws its picture and a frame instead of text.

- **Which lines.** All of a wrapping field's lines; only the first line of any other field.
- **Where.** A line starts at its own left, after its alignment, with its baseline its ascent below its top.
- **Pieces.** A line is drawn piece by piece. A piece runs to the end of its style run or to the line's last break, whichever comes first, so the spaces after the last word aren't drawn. Each piece starts where the last ended, by the last piece's width in its run's font. A line that starts inside a run carries on with that run's style.
- **Passes.** A line is drawn in up to three passes, the text's shadow first:
  1. when a run on the line has a shadow, the copies of each run with one, in the shadow colour (the second colour for kind 8), at its offsets;
  2. when a run on the line has a 3D shadow (kinds 7 and 8), those runs' copies again, in the other colour and the other way;
  3. the text, in each run's colour.

  A run without a shadow isn't drawn in the first two passes. A drop shadow is one copy at the offsets. A block or 3D shadow is *n* copies, copy *k* (1 to *n*) at *k*/*n* of the offsets, truncated, *n* the larger offset.
- **The call.** A piece is drawn with `ExtTextOut`, starting half the font's overhang to the left (at most half its average width), each character as wide as `GetCharWidth` gives less the overhang; a piece with no shadow starts the overhang further left. TrueType fonts have no overhang. A field with no room across is drawn with `TextOut`.

**Labels.** A labelled field's label and ": " are drawn left of the field by the label's width, on the text's first baseline, in the font and colour of its first run. Its shadow is drawn first: for a drop or block shadow pointing left and for a 3D shadow, the label starts right of that by the offset across.

## Evidence

- Measured on all the row-style charts in the goldens.
- Wrapping: 13 texts and 7 trees. The insets and lines from the master template: a two-line box drawn with insets of 4 when the master's were 4 and its own template's left was 8 (`s_m4` in the harness experiments). When the [writer id](../format/records/0x0002-0x0003-version.md) is 4, the open (`0x48C0E8`) calls `0x49C325`, which sets every box's template (`+0xBC`) to 0 unless the box is flagged `0x80` or has none; the box reader had set it from `0x0051` offset 32 (`0x496DD4`). All 5,792 box measures in `Data/measures.json.gz` use template `0x67`, 0. `Generated/Text/FieldLabelsShadow` (boxes naming template 3) with its template 0 deleted is refused.
- Several fields on a line: `Samples/Generated/Text/TwoFieldsOnALine`, `ThreeFieldsOnALine`, `FieldsSpread`. Wrapping fields and multi-field lines are made by edit, since no menu sets them in Microsoft's edition. Baselines: in the `li` probes that merge a sample's lines into rows (`Box/Title/Size/16ptTitle`, `Box/Title/Style/*Title`), "Name" in 14 pt Arial beside a 16 pt or bold title has its baseline at 120, 25 below the line's top at 95, the title's at 128. The painter keeps a 44-byte entry per field at the box's `+0x158`, its top at `+4` and its own height at `+0x10`.
- Wrapping on a line of several: samples `Generated/Text/WrapInRow` ("The quick brown fox jumps over" beside "Title", a word a line in the left half, 85 wide, "Title" at the line's top: the box 86 to 302), `WrapInRowSecond` (the wrapping field second), `WrapInRowOverRow` (a comment below the sixth line), `WrapInRowBoth` (both fields wrapping) and `WrapInRowOfThree`; test `test_a_wrapping_field_on_a_line_of_several_wraps_within_its_share`.
- Gaps: `0x42A5D6` sets each field's gap (offset 0 of its 20-byte entry): for each line above the frame and then each below, 1 after its first field and 0 after the next field, then for the frame's lines 1 after every field but the last. The placing loop in `0x440DAD` (`0x442F2B`) divides the width between the insets less the line's gaps by its fields, and moves on a share and a gap at a time, adding the left inset after an outside line's first field and to its share; the last share gets the right inset. The draw at `0x432886` sets the window origin to each field's place and aligns the text in its share. In `Generated/Text/MarkersFourFieldsOutside` (fields 119, 140, 138 and 70 wide) the gaps are 1, 0, 1, 0, the shares (562 − 2) ÷ 4 = 140, the box 322 to 902 and the texts at 337, 472, 613 and 792; in `MarkersFieldAboveFieldsInFrame` the field above the frame leaves the frame's three fields their gaps of 1, 1, 0. 232 probe charts with 2 to 4 fields on lines above, in and below the frame, 60 of them random templates, matched.
- A gap of 4 goes after a field with a vertical line after it (`02`) when the frame's lines all hold the same number of fields, more than one (`0x42A8A6`). Samples `Generated/Text/LinesInside*`: a row of two 183-wide fields with a line after the first is 4 + 183 × 2 wide, the box 388; with the line after the last, 1 + 4 + 183 × 2, the box 389; with a row of two over a row of one the line is ignored and the box is 385. A line under the first of three rows makes the box 4 taller and its second row 4 lower; under the first two, 8; under the last row, 4, though it isn't drawn (opened before the program saves, which drops it).
- An empty field keeps its share: sample `Generated/Text/EmptyFieldKeepsItsShare` puts Anna Smith, an empty Title and Note on one line; the box is 381 to 842 and Note is drawn at 729, in the third share. Under an empty line the room of a line under it isn't measured: with the name, a line under an empty row and a fourth row of text, the box is 86 to 170, the height of two rows, though the fourth row is drawn 4 lower (`Generated/Text/LinesInsideHorizontalEmptyRows` and probes).
- Trailing spaces: boxes named "Box ", "Bo x  ", "Box  " over "VP ", "Box two  ", " A " and "   ", and text-list boxes "List  " and "B ": the program draws "Box" and "Bo x", and sizes each box as without its trailing spaces; "  Box", "Box\t" and "A  B" keep theirs (`test_a_fields_trailing_spaces_dont_count`; sample `Generated/Text/TrailingSpaces`).
- Text shadows: measured with offsets (1, 1), (2, 2), (3, 1) and (−2, −2) on a two-line box for size, and with (2, 2), (3, 1), (−2, −2), (1, 3), (0, −4) and (2, −2) of every kind for drawing.
- Field labels: samples `Generated/Text/FieldLabelsTree` ("Name: " at the inset, 211, and "Ludwig van Beethoven" filling the rest of the 202-to-600 box; "Comment 1: " and "Comment 2: " both at 211, 316, below the box's bottom at 300), `FieldLabelsNameFormat` (a wrapping name in format 15 within the room after its label), `FieldLabelsRow` (labels at 442 and 823, the starts of two shares), `FieldLabelsRuns` (labels at 18 points and bold, as their fields' first runs), `FieldLabelsAligned`, and `FieldLabelsShadow`, `FieldLabelsShadowLeft` and `FieldLabelsShadow3D` (for a drop shadow (3, 2), a drop shadow (−3, −2) and a 3D shadow (2, 2), the label's own text at 205, 211 and 207, the insets at 205, 208 and 205); tests `test_a_field_label_starts_its_line_and_the_text_is_aligned_after_it` and those after it.
- The text painter: the box painter (`0x431EDC`) sets the window origin to each field's place (its entry at `+0x158`, 44 bytes), takes the text at the field's index or, when the entry's name format (`+0x1C`) is set, the text its `+0x48` names, and calls `0x4ABFC1`, which asks for one line unless the text's flags (`+0x20`) have `0x02`. `0x4F3525` draws the lines: `0x4F340A` counts a line's passes over its runs, from its first to the next line's first, and that one too when the next line starts inside it; a piece is the line's characters before its break (`+0x28`) or the run's rest (`+0x2C`, `+0x30`), and each is advanced by `GetTextExtentPoint` on the measuring DC. `0x4F3110` draws a piece; `0x4F2FF5` gives each character its `GetCharWidth` less the overhang and `0x4F2E6B` spreads the difference from the extent. `0x430FA4` draws a label from the field definition's text (`+0xD0`, at most 258 characters). Into a metafile (`0x53367C` set, as when the harness renders one) the painter selects each run's second font (`+0x34`, made by `0x4E7B63` at the run's size and as wide as its average character) and subtracts its overhang (`+0x20`); on a screen or printer, the first font (`+0x38`) and its overhang (`+0x24`). A selected box's text is drawn inverted only on screen. `ChartDrawing.Draw(GroupLayout, …)` ports these and matches the program's text on the 848 samples, the 13,858 corpus charts and the 292 charts of `Data/opened-fuzz.json.gz` that the program opens, which have random fonts, sizes, colours, shadows of every kind, labels, wrapping and several runs a field (60 of them in `Data/painted.json.gz`). The fuzzed charts' titles, which `ChartLayout` places in these tests, aren't compared.
- The missing-face substitution was measured on `Plus/Level2`, whose stored face name is garbage.
- Faces: the font table's names are read at `0x494F52`, which looks a face up by name and character set (`0x4DE01E`; `lfCharSet` is at `+0x17` of each 76-byte entry's `LOGFONT`), by name (`0x4DDF8C`) and through the aliases (`0x494AA0`). The alias routine keeps the last entry of the wanted character set and stops early only when `(family << 2) & lfPitchAndFamily` is set, which needs bit 6 or 7 of `lfPitchAndFamily`; the families (`FF_ROMAN` to `FF_DECORATIVE`) and pitches set neither. When it finds no font of the set, or one named System, it looks up a face set at run time (`0x52D810`), then calls `0x4DEF48`; every set the aliases want is installed in the harness. `0x4DEB14` makes a text's font: an index past the face map is entry 0, and an entry of −1 is used as an index into the list unchecked, so the `LOGFONT` is copied from 68 bytes before the list's block and the font's cache slot (`0x4DE3BF`, `+0x48` of an entry) is the list's `+4`. In the harness that `LOGFONT` names the face "@". 600 charts with random font tables (`python -m orgharness.opened fuzz`, with gaps, faces that aren't installed and character sets) give the program's face maps (`OpenedTests`).
- The alias over the record: with the font table moved before the templates, a face record of `Times`, `07 07 07` and then `01 00 06 00`, and a first template of no program, the program's record buffer holds `w Roman` after the template, which compiles with no field; with `Arial` in place of `Times` it holds `07 01 00 06 00` and places field 0 (`orgharness.templates`). `GroupReaderTests.AFaceRenamedThroughAnAliasIsWhatALaterTemplateReadsOn` checks both.
- Lines outside the markers: every sample with `04` and `05` put before the lines holding two of its fields, two placings each of eight (1,318 charts, the harness's `tm` set), match. Samples `Generated/Text/MarkersFrame`, `MarkersWrapOutside`, `Generated/Style/MarkersPairsMeetHighestMiddle`, `MarkersColumnPassesLinesBelow`, `MarkersOrgPlus16StartsAtFrame`, `MarkersEncloserGivesOrdinaryWidth`, `MarkersChainLinksWholeMiddle` and `Generated/Draw/MarkersAnchoredLine`; tests `test_lines_outside_the_template_markers_stand_above_and_below_the_frame` and those after it.
  - In `MarkersFrame` the root's frame is 119 to 170 (rectangle 120 to 169): "Boss" above it on a baseline of 110, so its line ends at 118, 2 above the rectangle; "Notes" below on 196, its line starting at 171.
  - A line beside the parent: at `0x424003` the row routine adds the box's height below its frame (`+0x3C` − `+0x34` − `+0xF0`) when `0x421C7C` says so. That routine walks the box's line records (`+0x158`, 44 bytes each, one per template line, `+0x114` of them; `+4` the line's top, `+0x20` set when it shows no text) from the first at or below the frame's bottom (`+0xF0`), and finds one with text at an even offset when its second argument is 1 (styles 2, 5 and 9) or an odd one when it is 0 (7, 16 and 18). With a 4-line template and markers on line 1, style 2 starts at 212 for texts N, T, H, "" and N, T, "", C alike; style 16 at 212 for the first and at the frame, 146, for the second.
  - Runs: the column routine hands the row routine (`0x421E72`) a range of the group's boxes, from `0x41DA68` one box at a time and from `0x41DB0C` the last row. The row routine clears the flag at `[ebp−0x54]` once on entry (`0x421F4B`) and sets it, with the side at `[ebp−0x68]`, at `0x42360B` or `0x423735` for a box whose group is beside its side; every later box in the range is then tested at `0x424003`. Measured on rows, staggered rows, pairs of four and five, fours of four to eight, columns and styles 8, 12, 15 and 16 with a column under one box (samples `Generated/Style/MarkersStemAfterSideColumn`, `MarkersPairsHangFromOwnBox`).
  - Packing: in `Generated/Style/MarkersRowPackedFromJoiningLine` the row below N7 hangs from its lines under the frame, its joining line at 420, and stands 24 right of N6, whose bottom is 428; with the joining line at 453 (`MarkersRowPackedToRunBottom`) it still does, as N5 beside N6 has a line below to 461; with N5's line gone it stands 23 further left, below N6's right part (the harness's `lv` probes, 36 charts each way).
  - Chains: with `04 05` on the first and second lines of `Style/Assistants24` the links are at 128, the middle of the whole 86-to-170 box, not 111.
  - A box enclosing a group: with markers round an empty Title, an enclosing box named "B2" is drawn 182 wide, but its root stays 92 (`em2` probes); without markers, an empty enclosing box widens it to 182.
  - Nothing between the markers: `Generated/Style/StackOverNestedTextList` with `05 04` on its second line draws its stacked box's fill down to 10485987 (`test_a_stacked_box_with_nothing_between_its_markers_is_placed_from_values_never_set`). Such charts are left out of the `tm` set.
  - `05`'s line first: in `Generated/Text/MarkersSecondLineFirst` (`05` on the name's line, `04` on the title's) the measure's placing (`0x442F2B`) sets the frame's top (`+0xE8`) to 52, where the title's line falls, and its bottom (`+0xF0`) to 19, the bottom insets and the empty frame's 9 after the name's line's start; the painter (`0x4323A3`) draws from the box's top + 52 down to its top + 19, so the root's border lines are at 138 and 103, its fill 103 to 138, its stem from 103 and its children's lines end at 277. In `Generated/Style/MarkersSecondLineFirstTextList` only the title is printed. The `cov1` probes `tmpl_after5_s0`, `s5` and `s18` match; `s6`, a stack, is drawn from values never set.
