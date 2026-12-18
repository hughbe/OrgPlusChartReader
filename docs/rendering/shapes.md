# Drawing shapes

The lines, rectangles, text boxes and pictures the user drew ([`0x0083` Shape](../format/records/0x0083-shape.md) and the records after it). They don't move any box.

Throughout, *o* is the shape's border's outer width and *o*′ = *o* − ⌊*o*/2⌋.

## Rectangles

The border is drawn **inside** the stored edges: ⌊*o*/2⌋ in on the left and top, *o*′ on the right and bottom.

So a 1 point rectangle stored 190..490 has its border lines at 191 and 489.

A rectangle with border style 0 still gets a hairline.

## Text boxes

### Size

| | |
|---|---|
| one that **doesn't wrap** (text-style property `0x06` clear) | is sized to its text: its right is its left + its widest line + 8 |
| one that **wraps** | keeps its stored width, and breaks its lines between words, or within a word too long for the width |
| either | grows down to its top + 8 + its lines |

### Outline

The outline is **outside** the rectangle: *o*′ outside its left and top, and ⌊*o*/2⌋ outside its right and bottom. Its fill (unless the default), shadow and border are drawn there as a box's are.

### With no border

A text box with border style 0 has no border, **unless it has a shadow**: a shadow, a shadow record, or the border record's [summary](../format/records/0x0053-border.md#shadow-summary) of one. Then it gets a 2-wide border, and its shadow is drawn with it.

### Text

The text starts 4 in and 4 down. Each line is its font's cell + 2 high, and is aligned in the width less 8.

## Lines

Types 3, 4 and 5 use their own [`0x0056`](../format/records/0x0056-line.md), or the canvas default line.

**Pen.** The pen of a drawn line, and of a connector, is the thickness rounded down to even, at least 1 and at most 12. So 0 and 1 draw 1 wide, 3 draws 2, and 13 and 14 draw 12. A group's connecting lines take the thickness as it is.

| Line | Drawn |
|---|---|
| horizontal | from the stored left to the right, at the top + ⌊pen/2⌋. Clipped to its length with 100 to each side. |
| vertical | down from the top, at the left + ⌊pen/2⌋. Clipped likewise. |
| free | corner to corner: from the top left to the bottom right with the shape's flag 0, and from the bottom left to the top right with flag 1. Unclipped. |

**A free line under 10** wide or tall is first made 10 that way, from its top left, when the file is loaded ([minimum size](../format/records/0x0083-shape.md#minimum-size)). So a line stored 190..490 across and 300..303 down runs from (190, 300) to (490, 310).

**Arrowheads** are as on [any line](connecting-lines.md#arrowheads). The line stops ⌊2.5 × pen⌋ short of a headed end, and its clip stops with it.

**Dotted and dashed** lines follow the [line patterns](connecting-lines.md#line-patterns): one rule for horizontal and vertical lines, another for a slope.

**Shadows** are as [line shadows](connecting-lines.md#connectors-and-drawn-lines).

## Pictures

Types 6 and 8 print only their picture. Picture shapes are drawn in a pass of their own, after the title and before every shadow, shape, connector and box, whatever their order in the file. Each is drawn over the shape's `0x0083` rectangle less 4 view units on each side, the inset a text box's text has. A pasted bitmap's shape is 8 larger than the bitmap, so the bitmap is drawn at one view unit per pixel unless the shape was resized. A picture in a box is drawn by the box painter instead ([drawing](drawing.md#pictures-in-boxes)), with the same three routines.

- **A packed bitmap** (`0x0085` kind 0) is one `StretchDIBits` of the whole bitmap over that rectangle. The pixels start after a colour table of 2, 16 or 256 entries for 1, 4 and 8 bits a pixel, and none for more, whatever `biClrUsed` says. A bitmap whose `biClrUsed` gives a shorter table is drawn from the wrong place.
- **A bitmap with a palette** (`0x0081` and its `0x0082`s) is drawn a band at a time, from the top, each `0x0082` a `StretchDIBits` of its rows across the whole width. Band *k* is drawn as tall as *H* × (the rows of bands 0 to *k*) ÷ (the bitmap's height), truncated, less what is drawn already, where *H* is the rectangle's height. A band is at least 1 tall and no taller than the room left, and the last band takes whatever is left. A bitmap drawn at its own size gets each band at its own rows; PasteBitmapLarge's bands of 17 rows drawn 147 tall are 24, 25, 25, 25, 25 and 23 tall.
- **A metafile** (`0x0085` kind 1) **isn't printed.** Its drawer does nothing while the program draws into a metafile, which is what printing, copying and embedding all do. On screen it is played with `PlayMetaFile`, clipped to the rectangle it is shown in. The window origin is 0, 0 and the window extent is the width and height of the `0x0085` rectangle; the viewport is the shown rectangle. A metafile that sets its own window origin and extent, as most do, replaces the program's.

On screen a rounded or octagonal picture shape is clipped to its outline. Into a metafile nothing clips it.

How pictures are stored is in [Pictures](../format/pictures.md).

## Kept on the page

A shape is **moved, not resized**, to stay 6 inside the margins of the pages: from the left and top margins to the [span](page.md#how-the-pages-are-settled) less the right and bottom margins. With no margins, a shape stored at any left from 0 to 6 is drawn at 6, and one stored at 2000 is pulled back until its right is 6 from the page's right. With a left margin of 144, one stored at 100 is drawn at 150.

The program saves a shape where it was kept. [Converting](../format/versions.md#opening-a-chart-from-another-edition) a chart from another edition keeps its shapes twice: as it opens, inside the pages it was settled on, and again inside the converted chart's pages.

What counts is the shape with whatever it reaches beyond its rectangle:

| Shape | Also counts |
|---|---|
| a rectangle or text box with a shadow | the shadow's room, as [a box's](reach.md#the-room-a-shadow-reserves) |
| a line with an arrowhead at either end | ⌊2.5 × its pen⌋ + 1 across it, above and below a horizontal line. That is 3, 6, 11, 21 and 31 for pens of 1, 2, 4, 8 and 12. The tips are on the line's ends. |
| a text box | its border's whole outer width on every side, since its border is drawn outside it. With a 2-wide border its rectangle is at least 8 from the top and left; with a 6-wide one, 12. |
| a rectangle | nothing: its border is drawn inside it |

### Stored off the page

No menu makes a shape with an edge below 0, but a file can hold one.

| Stored | Drawn |
|---|---|
| wholly above or left of the page (its bottom or right below 0) | on the far side, 6 short of it |
| a line or rectangle partly above or left of the page | **stretched** from 6 in to 6 short of the far side. A rectangle with its top at −1 runs the page's height. |
| a text box partly off | moved like any other |
| a text box sized wholly off (its bottom or right at 0 or less) | not drawn at all |

## Anchored shapes

A shape with an [`0x0097` Anchor](../format/records/0x0097-anchor.md) follows its box. This applies to every shape type.

1. **Centre it on the box.** The shape, with the room its shadow reserves, is centred on its box's rectangle's centre plus the anchor's two offsets, whatever its stored position. A text box is sized first. A box with [lines outside its frame](text.md#lines-outside-the-markers) counts them: the centre and the size below are the whole box's.
2. **Keep its distance if the box has grown.** Take the box as big as it was when anchored (the anchor's stored width and height, centred the same way). Along each axis on which the shape lies **wholly clear** of that box, it moves out by half what the box has grown since, truncated. Touching counts as overlapping. The box's size here is its outline's plus its outer border width.
3. **Keep it on the page**, as an unanchored shape is.

So a 300-wide rectangle anchored 221 left of a box stored as 140 wide, now 158, is drawn 9 further left. One anchored 220 left isn't moved.

## Evidence

- **Pictures:** the shape painter for type 6 (`0x45D075`) calls the band drawer `0x46246D` with class `0x6A` and the shape's rectangle at its entry's `+0x3C`, its `0x0083` rectangle less 4; for type 8, `0x45CD20` loads the picture with `0x45CBCA` and draws a packed bitmap with `0x4622A3`, a metafile with `0x4620B0`, and fills the rectangle (`FillRect`) when the picture can't be loaded. `0x4622A3` selects `NULL_BRUSH` and calls `StretchDIBits(left, top, width, height, 0, 0, biWidth, biHeight, bits, info, DIB_RGB_COLORS, SRCCOPY)` with the bits 40 + 4 × (2, 16 or 256) bytes in. `0x4620B0` returns at once when `0x53367C` is set. `0x46246D` points each band's `StretchDIBits` at the chunk's data (`+0x20`), with the shared `BITMAPINFO` (the `0x0081`'s from offset `0x41C`) given the band's rows as `biHeight` and the chunk's byte count as `biSizeImage`. `Samples/Generated/Picture/PasteStretched` and `PasteBitmapLargeStretched` are pictures whose shapes were made larger by edits; the goldens record every band's place and a digest of its pixels. `Picture/AfterRectangle` stores a picture shape after a rectangle it overlaps; the picture is printed first. `test_picture_shapes_are_drawn_before_the_other_shapes`, `test_a_metafile_picture_is_not_printed`, `test_stretched_bands_share_the_height_by_their_rows` and `test_a_packed_bitmaps_pixels_follow_a_table_sized_by_its_bit_count` rerun these.
- Measured on every sample with shapes: lines, rectangles, text boxes and pictures, from the 1995 build and the later one, the later build's stepped shadows on text boxes included. Arrowheads and pens were added to drawn lines by edit.
- **Text boxes with no border:** measured with drop and block shadows, with the summary cleared and set, on `TextBox/TextBox` and `TextBox/Shadow/ShadowBottomLeftBevel`.
- **Pens:** every thickness from 0 to 14.
- **Lines under 10:** the loader's rule is at `0x44803B` and the mouse's at `0x448F0C`. Found by 15 of 400 random lines that missed by this, and measured on lines 1 to 9 thick or wide (`Generated/Draw/LineThin`, `LineShallow`).
- **Arrowheads:** pens 1 to 12 on horizontal lines, 34 sloped lines and 400 random ones.
- **Inside the margins:** `0x4D4060`, which the title layout (`0x4D3558`) calls, keeps each shape inside the document's margins `+0x7A` and `+0x7E` and its span `+0x56` and `+0x5A` less `+0x82` and `+0x86`. Measured on 160 charts with margins from 0 to 400 and shapes near each edge, and 40 more on two pages with edge allowances of 0, 14 and 36 (`test_shapes_are_kept_6_inside_the_margins`). OrgPlus 4's `Acme Computers.opx` has a rectangle at 1488 to 1494 down; converted, the program saves it at 1479, 6 inside the bottom margin of 99 on a span of 1584 less its room. `Edition/FitToPagesShape` is moved 925 left as the chart opens fitted, then 11 up after the conversion.
- **Kept on the page:** every shadow type moved a text box at the corner by just its room. Arrowed lines at the top and the bottom of the page. Text boxes with borders of 1, 2, 4, 6 and 8 at all four edges. Stored off the page: rectangles, straight, diagonal and arrowed lines and a text box, with tops from −1 to −300 and lefts from −10 to −301.
- **Anchored shapes:** rectangles, straight and diagonal lines, lines with arrowheads, and text boxes with and without shadows (every shadow type moves an anchored text box by just its room), against boxes with no border, a hairline, 2, 6, a double and a thick double, with offsets up to 500 each way and stored sizes from 0 to 300 (`Generated/Draw/AnchoredRectangle`, `AnchoredLine`).
