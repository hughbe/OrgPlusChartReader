# Drawing

What the program draws once everything is placed, and in what order. [Drawing shapes](shapes.md) and [lines](connecting-lines.md) have their own pages.

## Order

The program draws the chart in one walk:

1. the title;
2. the root group's own lines, when it has several boxes;
3. each top-level box in turn.

**A box is drawn after everything below it.** For each of its groups in turn, the group's connecting lines are drawn in [segment order](connecting-lines.md#segment-numbers), then the group's boxes, each in the same way. Then the box itself:

1. its shadow;
2. its fill;
3. its text;
4. its border: the outer line, then the inner line.

So boxes overlap their shadows, and a box's text sits under its own border.

## Boxes

### Fill

A box is filled with its fill colour ([`0x0051`](../format/records/0x0051-box.md) offset 28): a filled polygon the size of its outline, with a null pen and a solid brush. The brush's colour is palette-relative (`PALETTERGB`, high byte 2).

**A default fill isn't painted at all.** When the colour's flag byte is 1 ([colours](../format/conventions.md#colours)), only the border is printed. An explicit white fill, as in every program-written chart, is painted.

### Border

The border is drawn over the fill as four lines along the outline, in this order: top (left to right), right (top to bottom), bottom (right to left), left (bottom to top).

- Their pen is the border's outer width and colour: 1 for a hairline, or 2, 4, 6 or 8.
- **A double border** adds four lines of its inner width. They lie inside the outer line by half the outer width + the gap + half the inner width: 5, 6 or 7 for the six double styles.
- **A dotted or dashed border** is drawn with the [line pattern](connecting-lines.md#line-patterns), edge by edge.

### Shapes

A box's shape ([`0x0053`](../format/records/0x0053-border.md) offset 4) is a rectangle, a rounded rectangle or an octagon. Its fill, every outline and its shadows follow the shape.

**The corner** of a rectangle is its shorter side × 0.25 (rounded) or 0.2 (octagon), the factor at most 0.4, truncated and rounded up to even.

| | Rounded | Octagon |
|---|---|---|
| **fill** | a `RoundRect` with a null pen over the outline (its right and bottom one past it), its corner ellipse twice the corner of the outline grown by the outer width | a polygon with a null pen, cut by the corner along both edges |
| **outline** | four `Arc`s, anticlockwise, then four lines between them | a polygon with a null brush, the outer line first |

**A rounded outline in detail.** With *d* twice the corner of the line's own rectangle (l, t, r, b) and *h* = *d*/2:

- the arcs are the circles in its corners, from (l + h, t) to (l, t + h) and so on round;
- the top line runs from (r − h, t) to (l + h − 1, t), and the right from (r, b − h) to (r, t + h − 2). The bottom and left are likewise, one short at the top;
- a double border draws its inner line first, and the outer line's circles are the inner's grown by the inset.

**A dotted or dashed shaped border** draws each arc or cut solid, clipped to its corner square reaching 100 outwards. Each straight edge is patterned from a unit clear of the corners, with clips that stop at its ends.

**Shadows** are outlines and fills of the same shape at their offsets. An octagon's corner is taken from each copy's rectangle.

### Lines inside boxes

Template opcodes `02` and `03` ([box templates](../format/records/0x0023-box-template.md#lines-inside-boxes)) are lines between a box's fields, drawn after its text and before its border, each with a pen of 1 in the border's colour, solid whatever the border's line style. Each opcode draws its own line, so two on one row or column draw it twice. Every line is clipped to the box's outline: its rectangle less half the border's outer width, the smaller half, on the left and top, and plus the larger half on the right and bottom, widened on each side by as much as the box's [shadow](#shadows) takes there.

**Under a row (`03`).** A row with a line under it has 4 more below it before the next row, which makes the box 4 taller if the row shows text ([several fields on a line](text.md#several-fields-on-a-line)). The line lies at the bottom of the field before it: the bottom of the row's text, or, after an empty field, the row's top. With operand 1 it runs across the text between the frame's insets, a rounded or octagonal box's corner inset not counted; with operand 0 it is 2 lower and runs across the box, between the centres of the border's innermost line. A row of nothing but empty fields takes no height, but a line under it is still drawn, at its top, and still moves the rows after it 4 down. Under the frame's last row, when the frame has more than one, it keeps its room but isn't drawn; under a row [outside the frame](text.md#lines-outside-the-markers), even the box's last, it is drawn, and the clip then also takes in the rows outside the frame, from the top of the first to the bottom of the last with its room.

**After a field (`02`).** These are drawn only when every row in the [frame](text.md#lines-outside-the-markers) holds the same number of fields, more than one; otherwise they are ignored. A line after a field is a column line: every row in the frame then has a gap of 4 after the field in that place, and the line runs down through every row. It stands 2 right of the field's share, or, when the box's middle is less than 4 beyond the share's end, 1 left of the middle, in line with the connecting lines. With operand 1 it runs between the frame's top and bottom insets, a rounded or octagonal box's corner inset not counted; with operand 0 from the innermost border line's top, less the smaller half of that line's width, to its bottom plus the larger half. So in a box with the default border, its outline 86 to 170, a column line runs from 85 to 171, or from 95 to 161 between the insets; with no border, from the outline's top to its bottom.

### Text

See [drawing text](text.md#drawing-text).

## Shadows

A box's [shadow](../format/records/0x0092-shadow.md). "Shape" means the box's outline, rounded or cut corners included. (*h*, *v*) are the offsets and *n* the larger of |*h*| and |*v*|. Steps are truncated towards 0.

| Type | Drawn as |
|---|---|
| 1 drop | one filled copy of the shape in the shadow colour: a filled polygon the size of the outline, with a null pen, moved by *h* + sign(*h*) and *v* + sign(*v*). That is (−5, +5) for offsets (−4, 4). |
| 2 block | *n* outlines of the shape in the shadow colour. Outline *k* (1 to *n*, nearest first) is moved ⌊*k* × *h* / *n*⌋ and ⌊*k* × *v* / *n*⌋. |
| 3 tapered | *n* outlines. Outline *k* is moved *k* × *v* / *n* vertically and **narrowed** by *k* × \|*h*\| / *n* on each side. |
| 4 flared | as 3, but **widened** by that much on each side |
| 5 raised | outline *k* moved by *k*/*n* of (*h*, *v*) in the shadow colour, and by *k*/*n* of (−*h*, −*v*) in the secondary colour, for *k* = 1 to *n*; then the border |
| 6 sunken | as 5, with the two colours swapped |
| 7 raised frame | as 5, but each outline is **grown**, not moved: by the step on the sides the offsets point to (right and bottom for positive offsets) in the shadow colour, and on the other sides in the secondary colour |
| 8 sunken frame | as 7, with the two colours swapped |
| 9 outline | one copy of the border's outline moved by (*h*, *v*), unfilled, in the shadow colour. A double border's inner line is in the secondary colour. |

The outlines of types 2–8 are drawn with the border's own widths and line style.

## The title

Part 1 of the [chart title](../format/records/0x0026-title-part-index.md) is centred between the left and right margins, and across as many pages as the chart is wide ([the page](page.md#across-the-page)).

- Its first baseline is 4 + its font's ascent below the top margin.
- Its lines are separated by carriage returns, and each takes the cell height + 2.
- Each line is word-wrapped to that width less an inset of 4 each side, as a box's wrapping text is ([text](text.md#wrapping)): between words, or within a word too long on its own. Each piece is centred across the whole width.
- It doesn't move with the chart's anchor.

So the 299-wide "Organization Chart Title" stays on one line on a page 307 wide between its margins, and on one 306 wide wraps to "Organization Chart" and "Title". On a page 58 wide it takes eight lines, "Org", "ani", "zati", "on", "Ch", "art", "Titl", "e", and the chart starts below them all ([the page](page.md#down-the-page)).

### The other parts

The title layout also places the other five parts:

- part 1 gets the page width less the side parts' width *w* on each side;
- parts 0 and 2 get the *w* at each side;
- parts 3–5 go at the bottom of the page area: its top + the page height − their height − 4.

In Microsoft's edition *w* is 0 and the side parts' height is forced to 0, which is [why a writer must leave them empty](../format/records/0x0026-title-part-index.md#only-part-1-works-in-microsofts-edition).

## The chart frame

A border round the chart at the margins ([`0x0095`, `0x0096`](../format/records/0x0053-border.md#the-chart-frame)).

- Its rectangle runs from the left and top margins to the page width and height less the right and bottom margins.
- It is enlarged by the border's own widths, and drawn with the same painters as a box's border and shadow.
- It isn't drawn when its border style is 0, as in every sample, or when it would fall outside the printer's printable area.

## Evidence

- **Boxes and text:** measured on all the row-style charts in the goldens. Default fills: `Generated/Colour/BoxDefault`.
- **Shapes:** the corner routine is at `0x42D580`. Measured on `Generated/Shape`: both shapes with every border style, every shadow and the dotted border line, and both on `Lots.opx`.
- **Unbounded clips:** after some shadows, such as a stack frame's block, tapered, flared or outline shadow (types 2, 3, 4 and 9), the program leaves a clip region reaching 2²⁷ every way, so the lines drawn next record that clip. It clips nothing, and `orgharness.scene` reads it as no clip.
- **Lines inside boxes:** the box painter is `DrawPosition`, at `0x431EDC`. It draws a line after a field at `0x432FC5`: from the field's place and width, 2 right, unless the box's middle (`+0x60`) lies strictly between the share's end and 4 beyond it, when 1 left of the middle. The line routine `0x433B56` clips to the outline and calls `0x433AEF`, which draws a line once each way when its last argument is set. Measured on the samples `Generated/Text/LinesInside*` (21 charts: lines under the first, middle, two and last rows, inset and to the border; column lines in one row, in tables of two rows, after the first or last field, under the first row only, and with rows of two over one; to the border of rounded and octagonal boxes and of a double border) and probes with no border, a hairline, 3 pt single and a thick-inside double border: the full lines' ends and the clips follow the innermost line, as above. In rows of two fields the line after the first, 197-wide shares from 413, is at 611, the box's middle 612 less 1; in rows of three, 197-wide shares from 312, at 511 and 712. `0x42A5D6` decides which lines are drawn, from `0x42A711`: it counts the frame's lines, clears the line-after flag (`+8` of each 20-byte field entry) on every field unless each frame line holds the same number of fields, more than one, gives a field with that flag, or below one with it in an earlier row, a gap of 4, and clears the line-under flag (`+4`) of the fields on the frame's last line only when the frame has more than one line (`0x42A9BD`). Samples `Generated/Text/LinesInsideHorizontalAfterEmptyField` (the line at 95, the row's top), `LinesInsideHorizontalEmptyRows` (the name and three empty rows, lines under the first three at 128, 132 and 136, the box 86 to 141, the height of one row and one room), `LinesInsideHorizontalOneRow` (a template of one line: its line drawn at 128), `LinesInsideHorizontalShadow` (a drop shadow 6 down and right: clip 507, 85, 716, 214) and `LinesInsideHorizontalInsetRounded` and `LinesInsideVerticalTableInsetOctagon` (lines at the template's insets, 9 in, not the shape's). Probes of empty rows: a line under an empty row between two of text moves the second 4 down without the box growing; two such move it 8. The `li` probe set puts random `02` and `03` into every sample's templates, some with their lines merged into rows of two or three fields; 1,355 charts, of which those not in stacks, text lists and enclosures match.
- **Shadows:** the shadow painter at `0x42F614` draws types 1–4 and 9, and the border painter at `0x43006B` types 5–8. Measured with offsets (2, 2), (4, 2), (−2, 3), (3, 1), (1, 3), (2, 5) and (5, −2) on charts of two boxes.
- **The title:** the title layout routine is at `0x4D3558`, and the word-wrap loop at `0x4E7BE0`. Wrapping measured with the default title on pages 290 to 329 wide between their margins (it wraps up to 306) and 56 to 59 wide (a 56 or 57 wide page puts the chart on two, where it fits): `Samples/Generated/Layout/TitleWrapped` and `TitleWrappedInWords`.
- **The chart frame:** the routine that builds its rectangle from the page margins is at `0x4AAED6`.
