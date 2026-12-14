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

Template opcodes `02` and `03` ([box templates](../format/records/0x0023-box-template.md#lines-inside-boxes)) are lines between a box's fields, drawn after its text and before its border, each with a pen of 1 in the border's colour, solid whatever the border's line style. Each opcode draws its own line, so two on one row or column draw it twice. Every line is clipped to the box's outline: its rectangle less half the border's outer width, the smaller half, on the left and top, and plus the larger half on the right and bottom, widened on each side by as much as the box's [shadow](#shadows) takes there. A box enclosing a group (style 19) counts only its own part: the clip ends at that part's bottom.

**Flat boxes.** A box in a [stack or text list](lists-and-stacks.md) is drawn without its border, but its lines keep inside the border and shadow it would have. They are placed in, and clipped to, its outline, or for a text list's box an outline 1 wider each side and 1 lower; less, on each side, the room the shadow would take there and the border's whole width (outer + gap + inner). A line between the insets lies that far inside the template's insets; a line to the border lies at the innermost line's middle, from the whole width less that line's pen to the side, as in a bordered box.

**Under a row (`03`).** A row with a line under it has 4 more below it before the next row, which makes the box 4 taller if the row shows text ([several fields on a line](text.md#several-fields-on-a-line)). The line lies at the bottom of the field before it, as tall as that field's own tallest font (or its wrapped lines), not the row's: so under the shorter of two fields on a row it is higher than the row's bottom. After an empty field it lies along the row's top. With operand 1 it runs across the text between the frame's insets, a rounded or octagonal box's corner inset not counted; with operand 0 it is 2 lower and runs across the box, between the centres of the border's innermost line, and in a rounded or octagonal box it is cut where it meets the shape at that height: in an octagon with corner *c*, *d* below the top (*d* < *c*), it starts *c* − *d* in from each side, and *d* above the bottom, *c* − *d* + 1 in on the left and *c* − *d* on the right; in a rounded box with corner radius *r*, *e* inside the corner's band, the arc's half-width at that height, ⌊√(*r*² − *e*²)⌋, from the corner's centre, + 1 at the top. The shape is the outline, less the border's inset for a double border, with its corner as the border draws it. A row of nothing but empty fields takes no height, but a line under it is still drawn, at its top, and still moves the rows after it 4 down. Under the frame's last row, when the frame has more than one, it keeps its room but isn't drawn; under a row [outside the frame](text.md#lines-outside-the-markers), even the box's last, it is drawn, and the clip then also takes in the rows outside the frame that show text, from the top of the first to the bottom of the last with its room; an empty row with a line under it doesn't stretch the clip.

**A room the program overwrites.** Before it spaces the lines, the program sets a word of each field to 1 for the first field of every template line outside the frame, and to 0 for the field after it. Its fields (20 bytes each) are followed by its template lines (24 bytes each), so where that field after the first is past the template's last field, the 0 lands in the lines: 20 × *j* bytes in, for the *j*-th field past the last. When that is a line's first word, its room under it: so when the first field of a template line outside the frame is the template's last field, line 0 loses its room, and the rows below it stand 4 higher. A template line outside the frame holding no field writes the 1 there as well, before the 0 after it. Only the room changes: the line under the row is still drawn.

**Where the frame is drawn.** The program measures a box without the room under rows of empty fields, but places its lines with that room, and draws the frame where the markers' lines fall in that placing. So when the template's second marker stands on one of its lines, the frame is drawn lower at the bottom by the room under every row of empty fields before that line, above the frame and in it, and when the first marker does, lower at the top by the room under those above the frame. The lines below the frame, the lines inside the box and the stem down from it, and a connector's end, follow the frame as drawn. The box is laid out, and its lines inside are clipped, by its measured height: so its fill, border and lines can reach below where the boxes under it are packed from. A room [the program overwrites](#lines-inside-boxes) with 0 adds nothing.

**A frame with no lines.** A stacked box, or a box enclosing a group, whose template shows no lines at all, as when both markers stand on one template line, is drawn from a top the program never sets: its frame's top is whatever the stack held from the last routine to use it, and its bottom the box's height. The renderer draws the whole box.

**After a field (`02`).** In the [frame](text.md#lines-outside-the-markers) these are drawn only when every template line in it, empty ones too, holds the same number of fields, more than one; otherwise they are ignored. A line after a field is a column line: every row in the frame then has a gap of 4 after the field in that place, and the line runs down through every row. On a row outside the frame it is always drawn, and keeps the gap of 4 after its field, except after the row's first two fields, whose gaps the program overwrites with 1 and 0 ([above](#lines-inside-boxes)); there the last field's share takes in the right inset, so a line after it stands 2 right of the box's rectangle. A line after a field alone on its row stands 2 right of the row's whole width less that field's gap: outside the frame, 1 right of the box's rectangle. It stands 2 right of the field's share, or, when the point where the line below leaves the box is less than 4 beyond the share's end, 1 left of that point: the box's middle, or, over a column or style 9 stack (styles 2, 5, 7, 9, 16 and 18), the column's line. In a box enclosing a group, a line between the insets stops as far above its own part's bottom as it starts below the top. With operand 1 it runs between the frame's top and bottom insets, a rounded or octagonal box's corner inset not counted; with operand 0 from the innermost border line's top, less the smaller half of that line's width, to its bottom plus the larger half. So in a box with the default border, its outline 86 to 170, a column line runs from 85 to 171, or from 95 to 161 between the insets; with no border, from the outline's top to its bottom.

### Text

See [drawing text](text.md#drawing-text).

### Hidden boxes

A hidden box ([`0x0051`](../format/records/0x0051-box.md) offset 6) keeps its size and place, but nothing of it is drawn: no shadow, fill, text or border. The lines that meet it are drawn as though it had no border:

- they end at its border's outside: ⌊*o*/2⌋ above and left of its drawn outline, ⌈*o*/2⌉ below and right, *o* its border's outer width. So a drop to a hidden box with the default border stops 1 above its outline, its stem starts 1 below it, and a column's branch from its right ends 1 right of it;
- a drop to a hidden box that has groups below it runs on through it to where its stem starts, so the line looks unbroken;
- a column below it hangs from its centre, as below a silent position ([columns](columns.md#where-the-line-is)).

❓ In columns, pairs, fours and trunks, hidden boxes also change how the line and branches run past them.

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

The outlines of types 2–8 are drawn with the border's own widths and line style. Those of types 5–8 are drawn as the border is: for a double border, each has the inner line too, in the same colour, and a rounded box's outer line takes its corners from the inner line's, grown by the distance between the lines.

A box with no border has no shadow drawn: it [reserves no room](reach.md#the-room-a-shadow-reserves). A box enclosing a group (style 19) with no border still paints its own part inside the room the shadow would take at the sides.

## The title

Part 1 of the [chart title](../format/records/0x0026-title-part-index.md) is centred between the left and right margins, and across as many pages as the chart is wide ([the page](page.md#across-the-page)).

- Its first baseline is 4 + its font's ascent below the top margin.
- Its lines are separated by carriage returns, and each takes the cell height + 2.
- Each line is word-wrapped to that width less an inset of 4 each side, as a box's wrapping text is ([text](text.md#wrapping)): between words, or within a word too long on its own. Each piece is centred across the whole width.
- It doesn't move with the chart's anchor.
- **The placeholder "Chart Title" isn't printed.** When part 1's whole text is "Chart Title", in any case, nothing is drawn, but its line still takes its room. The program prompts with that text on screen, and a [text import](../format/text.md) gives a chart that title.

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

- Shadows of double borders: borders 22, 23 and 31 with shadow types 2 to 9, rounded and octagonal boxes with types 5, 7 and 9: 30 charts, every outline where the program draws it. Org Plus for Windows 3.0's `Samples/OrgPlus3/SAMPLE3.OPX` has a double-bordered box with a raised shadow. No border: boxes with each shadow type, none drawn (11 charts).
- **Boxes and text:** measured on all the row-style charts in the goldens. Default fills: `Generated/Colour/BoxDefault`.
- **Shapes:** the corner routine is at `0x42D580`. Measured on `Generated/Shape`: both shapes with every border style, every shadow and the dotted border line, and both on `Lots.opx`.
- **The title placeholder:** the title painter (`0x4AAC0D`) loads string 720, "Chart Title", at `0x4AAD2F` when printing, and when part 1's text has its length and `lstrcmpiA` (`0x4AADE0`) finds them equal, empties the text for the drawing (`0x4AAE12`). Every text-import sample (`Generated/TextImport`) has the title "Chart Title" and prints none, with its boxes where a one-line title puts them; changing it to "Chart Titlf" or "Chart  Titl" prints it at 551,29, and "chart title" doesn't (`test_the_title_placeholder_isnt_printed`).
- **Hidden boxes:** the box painter skips a hidden box (`0x43205D`). `0x421DB4`, which gives the room a box's border takes beyond its outline for its lines, returns none for a box flagged hidden (`0x04`) as for a silent position (`0x80`); the column routine adds a line through a hidden box that has a group below it (16 blocks such as `0x41E25F`). Measured on rows, a column and an assistant, with borders 1, 12 and 14 (outer widths 2, 4 and 8): with border 14 a drop to a hidden box with groups below runs from 160 to 247 and its stem from 247, where a drawn box's are 186 and 243; a hidden childless box's drop ends at 182 under each border; a column below a hidden box has its line at the box's centre, 612, and its box 22 right of it (`test_a_hidden_box_isnt_drawn_and_its_lines_meet_its_borders_outside`; `Generated/Org/LostBranch`, where the import leaves Q hidden). 38 of 174 random styled trees with about a third of their boxes hidden match; the rest differ only in lines.
- **Unbounded clips:** after some shadows, such as a stack frame's block, tapered, flared or outline shadow (types 2, 3, 4 and 9), the program leaves a clip region reaching 2²⁷ every way, so the lines drawn next record that clip. It clips nothing, and `orgharness.scene` reads it as no clip.
- **Lines inside boxes:** the box painter is `DrawPosition`, at `0x431EDC`. It draws a line after a field at `0x432FC5`: from the field's place and width, 2 right, unless the box's middle (`+0x60`) lies strictly between the share's end and 4 beyond it, when 1 left of the middle. The line routine `0x433B56` clips to the outline and calls `0x433AEF`, which draws a line once each way when its last argument is set. Measured on the samples `Generated/Text/LinesInside*` (21 charts: lines under the first, middle, two and last rows, inset and to the border; column lines in one row, in tables of two rows, after the first or last field, under the first row only, and with rows of two over one; to the border of rounded and octagonal boxes and of a double border) and probes with no border, a hairline, 3 pt single and a thick-inside double border: the full lines' ends and the clips follow the innermost line, as above. In rows of two fields the line after the first, 197-wide shares from 413, is at 611, the box's middle 612 less 1; in rows of three, 197-wide shares from 312, at 511 and 712. `0x42A5D6` decides which lines are drawn, from `0x42A711`: it counts the frame's lines, clears the line-after flag (`+8` of each 20-byte field entry) on every field unless each frame line holds the same number of fields, more than one, gives a field with that flag, or below one with it in an earlier row, a gap of 4, and clears the line-under flag (`+4`) of the fields on the frame's last line only when the frame has more than one line (`0x42A9BD`). Samples `Generated/Text/LinesInsideHorizontalAfterEmptyField` (the line at 95, the row's top), `LinesInsideHorizontalEmptyRows` (the name and three empty rows, lines under the first three at 128, 132 and 136, the box 86 to 141, the height of one row and one room), `LinesInsideHorizontalOneRow` (a template of one line: its line drawn at 128), `LinesInsideHorizontalShadow` (a drop shadow 6 down and right: clip 507, 85, 716, 214) and `LinesInsideHorizontalInsetRounded` and `LinesInsideVerticalTableInsetOctagon` (lines at the template's insets, 9 in, not the shape's). Probes of empty rows: a line under an empty row between two of text moves the second 4 down without the box growing; two such move it 8. Where the line below leaves the box is the box's `+0x60`, set by the row routine at `0x423BBB`: half the rectangle's width (with the shadow's room on each side, `+0x80` and `+0x88`), or for styles 2, 5 and 9 below it the column's line at `0x4236B0`, and for 7, 16 and 18 at `0x4237E5`; in `Generated/Text/LinesInsideEncloser` the root, over a column, has it at 39 of 318, so its line after the name stays 2 right of the share at 582. The line under a field is placed at `0x432DB4` (between the insets) and `0x432F0A` (to the border) from the field's entry (44 bytes each, at the box's `+0x158`): its top `+4` and its own height `+0x10`. In `li_Box_Title_Style_BlackTitle_1` the full line after "Name" is at 130, 95 + 33 + 2, under a 53-tall black title beside it, and the inset line after the title at 148. Across a shaped box `0x431B4F` gives the line's ends from the shape at that height: in `li_Generated_Shape_OctagonChart_1`, an octagon from 366 to 685 and 1 to 109 with corner 22, the line at 16 runs 373 to 678; in `li_Generated_Text_LinesInsideHorizontalFullRounded_2`, a rounded box from 1 to 588 and 1 to 64 with radius 16, the line at 49 runs 2 to 587. In flat boxes the room from `0x43833A` (the border's widths, `+0x70`, `+0x74`, `+0x78`, and the shadow's, `+0x80` to `+0x8C`) is kept: samples `Generated/Text/LinesInsideStacked` (style 9 stacked boxes with 8-wide borders: the inset line at 126, 529 to 660, the full one at 165, 517 to 672), `LinesInsideTextList` (a text list's boxes) and `LinesInsideEncloser` (a box enclosing a style 19 group: clipped to 483, 215, 801, 299). `0x42A5D6` counts the frame's lines from `+0x24` to the smaller of `+0x28` and `+0x30` (`0x42A711`) and clears and spaces the line-after flags of those lines only (`0x42A7E6`): in `li_Generated_Text_MarkersThreeFieldsOutside_2`, both markers first, the frame is empty and the line after the title, outside it, is still drawn at 614 with no gap. A line outside the frame takes in the room below a row only when it shows text: in `li_Generated_Style_MarkersStemAfterSideColumn_0` the line under an empty row lies at 303, clipped at 301. The `li` probe set puts random `02` and `03` into every sample's templates, some with their lines merged into rows of two or three fields; 1,355 charts, of which all but one match: `MarkersEncloserGivesOrdinaryWidth_2`, whose frames the program draws from a value it never sets (below). Which room the program overwrites: `0x494380` reads the template into 20-byte fields and then 24-byte lines, and `0x42A65C` and `0x42A6B1` index the fields from each outside line's first, so past the last field they write into the lines; `Generated/Text/LinesInsideOverwrittenRoom` (the name, a line under it, above the frame, then Note alone on the last line below) has the line at 120 but the frame from 119, and in `li_Generated_Style_MarkersOrgPlus16StartsAtFrame` line 0's room is lost the same way. Gaps outside the frame: `Generated/Text/LinesInsideVerticalOutsideGaps` (four fields on a line below the frame, lines after each, at 510, 610, 709 and 820, the box 400 to 823); `LinesInsideVerticalAloneOutside` (the name alone, its line at 695, the box's rectangle 529 to 695 less 1). The x of a line after a field is placed at `0x432FAE` from the field's place and share. The frame's height is measured at `0x442714`: only lines with text add their room and height, so `Generated/Text/LinesInsideEmptyFrame`, three empty rows with lines under them, is 27 tall, the name's line and a frame of 9. Where the frame is drawn: the measure (`0x440DAD`) sets the box's rectangle (`+0x30`, `SetRect` at `0x443414`) from its measured height, and `0x4434BC` its frame (`+0xE4`) from the placing loop at `0x442F2B`: its top (`[ebp−0x5D8]`) is the placed y at the first marker's line (`0x44300E`) and its bottom (`[ebp−0x608]`, `0x443069`) the placed y after the second marker's line's insets and the frame's padding to its minimum; the painter draws from those (`0x4323A3`). The layout uses the measured height, `+0x40`. In `Generated/Text/LinesInsideDrawnFrameBelowEmptyRow` an empty row with a line under it starts the frame: `+0x40` is 49, the frame's bottom 57, and the box is drawn from 86 to 141, 4 below its layout, with the stem from 141 and the line below the frame at 167, but the lines inside clipped at 171, the layout's; in `li_Generated_Connector_MarkersHeadsSwapped_1`, boxes with no text and a line under the frame's empty row, `+0x40` 36 and the frame's bottom 44: drawn to 128, the stems and connectors from there. With the room overwritten (the same template with the second marker's line holding only the last field) the frame's bottom is 53 and the box is drawn as laid out. A frame with no lines: in `li_Generated_Style_MarkersEncloserGivesOrdinaryWidth_2` both markers stand on one line, the loop runs no line, and the enclosed boxes' frames are drawn from the 64 the previous box's measure left at `[ebp−0x5D8]` (fills at 299 to 327 in boxes laid out at 263 to 299), the encloser's from 1. A text list's frame: `Generated/Text/LinesInsideTextListMarkerMidLine` (the first marker after the name on its line, the second on the next: the list's boxes show the name and title, lines after them at 641 and 792, the comment not shown).
- **Shadows:** the shadow painter at `0x42F614` draws types 1–4 and 9, and the border painter at `0x43006B` types 5–8. Measured with offsets (2, 2), (4, 2), (−2, 3), (3, 1), (1, 3), (2, 5) and (5, −2) on charts of two boxes.
- **The title:** the title layout routine is at `0x4D3558`, and the word-wrap loop at `0x4E7BE0`. Wrapping measured with the default title on pages 290 to 329 wide between their margins (it wraps up to 306) and 56 to 59 wide (a 56 or 57 wide page puts the chart on two, where it fits): `Samples/Generated/Layout/TitleWrapped` and `TitleWrappedInWords`.
- **The chart frame:** the routine that builds its rectangle from the page margins is at `0x4AAED6`.
