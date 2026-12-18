# Connecting lines

The lines from a parent box to the boxes of a group. They aren't stored: the program draws them from the box positions once the chart is laid out.

This page also covers what all lines share: pens, shadows, dash patterns, clipping and arrowheads.

## Rows

| Group | Lines |
|---|---|
| **one box** | a single vertical line, from the middle of the parent's outline bottom to the middle of the child's outline top |
| **several boxes** | a **stem** straight down from the parent's centre, from its outline bottom to the joining line; the **joining line**, at [its height](rows.md#levels), from the first child's centre to the last child's; and a **drop** from the joining line to each child's outline top, at the child's centre |

**The joining line is drawn in pieces**: one for each gap between neighbouring children. The gap the stem meets (the first one with left ≤ stem ≤ right) is split in two at the stem.

So three children under a centred parent give pieces 406..612, 612..612 and 612..818. The middle one has no length and isn't drawn.

### Top-level boxes

When the root group has several boxes, they hang from a joining line too.

- It is at the chart's top ([down the page](page.md#down-the-page)) + `0x0054` offset 10 + the group's drop.
- The stem position is where a parent would be centred over them: over the top boxes themselves, not their subtrees.
- No stem is drawn above it.

## Columns, pairs, fours and text lists

In the program's drawing order:

1. **The line from the parent down**: to its first box's middle for styles 2, 3 and 5, or a stem to the joining line for style 4.
2. **A branch** from the line to each box's near side, at its middle: from the line to a box on its right, or from a box's right edge to the line on its left.
3. **Each line's pieces**, from one box middle to the next (from the joining line, for style 4).
4. For style 4, **the joining line**, from the first line to the stem and on to the second.

A root group's column starts at its first box, with nothing above. A single box at the top has no lines at all, though its group is a column.

Some pieces are drawn twice, once each way: the line down to a row of two, and style 4's joining line. They print the same pixels.

[Stacks](lists-and-stacks.md#drawing) and [co-managers](assistants-and-co-managers.md#the-second-joining-line) draw their own lines.

## Segment numbers

Each piece of a group's lines is a numbered **segment**. A [lines section](../format/structure.md#the-lines-section) styles a segment by its number, and an [arrowhead](../format/records/0x0094-arrow.md) names one.

### Rows

| Segment | Line |
|---|---|
| 0 | the stem |
| 1 to *n* | the drops to the *n* children, in order |
| *n* + 1 onwards | the joining line's pieces, left to right, the stem's gap counting as two |

A group of *n* ≥ 2 children has 2*n* + 1 segments. With three children, segment 5 is the piece of no length.

### Columns, pairs and text lists

| Segment | Line |
|---|---|
| 0 | the line down, which ends at the first box's middle |
| then | a branch to each box |
| then | the line's pieces: each later row adds one |

### Fours

| Segment | Line |
|---|---|
| 0 | the stem |
| then | a branch to each box |
| then | each line's pieces: one **per row** of the group, starting at the joining line. The number is kept even where that line has no box in the row. |
| last | the joining line's two pieces |

So fours of five boxes are: 0 the stem, 1–5 the branches, 6–7 the first line's pieces, 8–9 the second's (9 isn't drawn), and 10–11 the joining line.

### Co-managers

As a row, then the rises, then the second line's pieces.

## Pens

A group's lines start from the canvas default line (`0x0056` in the canvas section). In the group's lines section:

- the last entry for **segment 0** sets the thickness and colour of **every** segment;
- each entry sets the **style** of its own segment only. Style 0 hides it;
- an entry for another segment changes nothing else;
- an entry numbered at or beyond the group's segment count is ignored.

A solid line is printed as one line, with a pen of the line's thickness and colour. A group's connecting lines take the thickness as stored; [drawn lines and connectors](shapes.md#lines) round it.

## Clipping at boxes

A line that meets a box is clipped at the box's outline, so the pen's round end doesn't reach into the box.

| Line | Clipped |
|---|---|
| a stem | from the parent's outline bottom to 100 below the joining line |
| a drop | from 100 above the joining line to the child's outline top |
| a group of one box's single line | from the parent's outline to the child's |
| the joining line's pieces | not clipped |
| a column's line down from the parent | at the parent, as a stem |
| a branch | at its box's side, with the margin past the line |
| a column's pieces between box middles | not clipped |

Each clip also reaches 100 to the sides.

## Line patterns

Dotted and dashed lines ([line styles](../format/records/0x0056-line.md#line-style)). The same painter draws borders.

### Straight lines

The painter takes a **unit** equal to the pen width, kept between 2 and 6. It draws a patterned line as one GDI line per dash, clipped to the dash.

- **Dashes.** A dash is 3 units and a dot 1, each followed by 1 unit off.
- **Direction.** They are counted from the line's left or top end, whichever way the line is drawn. A dashed box's bottom edge runs left to right and its left edge top to bottom.
- **The end.** The pattern stops 1 unit short of the far end, cutting the last dash there. Then a last solid unit, from 1 unit before the end to the end, closes the line. So a box's corners are always drawn.
- Each straight segment starts the pattern again.

So a dashed 1 point top edge from 534 to 690 is dashes 534–540, 542–548 … 678–684, a short dash 686–688, and the solid unit 688–690.

**How each dash is drawn.** As a line from the line's start to the dash's end, after `SaveDC` and `IntersectClipRect` with a band from the dash's start to its end. `RestoreDC` then puts the pen back at the line's start for the next dash. The band reaches 100 to each side of the line. The first dash's band also starts 100 before the line, and the last unit's runs 100 past its end, so the line's round ends are kept.

On a connecting line, each dash's clip is narrowed to the line's own clip at a box.

### Lines on a slope

A drawn line on a slope isn't cut the same way. With *w* the pen width (**not** kept between 2 and 6):

- a dot is *w* long and a dash 3*w*, each followed by 2*w* off;
- *L* is the line's length and *n* = ⌊*L*⌋;
- a point *a* along the line is the start plus *a* × the unit direction, each offset truncated.

Then:

1. The pen starts at the line's start. While *n* − *k* is beyond the distance so far (*k* is the piece's length, but 3 when *w* is under 3), a piece is drawn from the pen to the point a piece further on.
2. The gap is added. If that runs past *n* − *k*, the pen stays where the piece ended. Otherwise it moves to the next piece's start.
3. Last, one line is drawn from the pen to the point *n* along, even when that has no length.

So the last dot or dash merges into that end, or the last gap is drawn solid.

## Line shadows

A [`0x0093` LineShadow](../format/records/0x0092-shadow.md): the group's own, or the canvas default. Each segment's shadow is copies of the segment, in the line's pen, drawn before it.

| Shadow | Copies |
|---|---|
| drop, tapered, flared, raised, sunken, outline | one, moved by the offsets, in the shadow colour |
| block | one at each step *k* = 1…*n* towards the offsets (*k*/*n* of each offset, truncated; *n* the larger offset), in the shadow colour |
| raised frame | those steps in the shadow colour, then the steps the other way (−*k*/*n*) in the second colour |
| sunken frame | as a raised frame, with the colours swapped |

A copy is clipped as the segment is, from its own ends.

**A frame's copies keep the ends that meet boxes where they are**: a stem's start, a drop's end, both ends of a single line, a branch's end. So a line from box to box only moves across.

### Connectors and drawn lines

They take shadows the same way. A [`0x0093`](../format/records/0x0092-shadow.md) follows their `0x0056`; a connector without one has the canvas default.

- **A connector's** copies are its whole path moved, piece by piece with their clips. A frame's keep the path's first and last points, the ends on boxes, where they are along their pieces.
- **A drawn line's** copies are the line moved, clip and all, frames included.

## Arrowheads

An [`0x0094`](../format/records/0x0094-arrow.md) puts a head on one end of a line. [Which end](../format/records/0x0094-arrow.md#which-end) is on the record's page.

### The shape

The head is a filled triangle with its tip on the line's end point. With *w* the line thickness, at least 2:

- its two corners are 5*w* from the tip;
- each is at asin(⌊5*w*/2⌋ ÷ 5*w*) to the side of the line: 30° for an even *w*.

With θ = atan2(*y*₂ − *y*₁, *x*₁ − *x*₂) for the line from (*x*₁, *y*₁) to (*x*₂, *y*₂), each corner's offsets are 5*w* cos(θ ± that angle) and 5*w* sin(θ ± that angle), truncated. They are added to the end's tip (the sine subtracted), or taken from the start's (the sine added).

The polygon lists the tip, the + corner, then the − corner.

So on a horizontal line the head is ⌊4.33*w*⌋ long and 2.5*w* each side. A 1 point line (thickness 2) gets a head 8 long and 10 wide; a 6 point line (12) one 51 long and 60 wide.

**Precision.** The program works in the FPU's extended precision, so a sine of 30° comes out a whole 5 where doubles give 4.999…. The C# renderer takes anything within 10⁻⁹ of a whole number as that number.

### The line under it

The line stops inside the head, short of the tip:

| Line | Stops short by |
|---|---|
| a drawn line | ⌊2.5 × pen⌋, with the pen width as it is (2 for a hairline's 1) |
| a connector | one pen width (1 for a hairline, 12 for a 12 pen) |
| a group's segment | one pen width, as it is |

Its clip stops with it.

### On a group's lines

In a group's [lines section](../format/structure.md#the-lines-section), an `0x0094` names a [segment](#segment-numbers). A segment takes heads only when it meets a box at one end or both, the ends its line is [clipped at](#clipping-at-boxes):

- end 0 puts the head on the segment's upper or left end, and end 1 on its lower or right end, whichever of them meets the box;
- a segment with both gets one head, at the end that meets the box;
- a segment that meets boxes at both ends gets the heads of its start only in a group of one line or a chain (styles 24, 26 and 32);
- the stem down from a silent position gets no head at its top, except in a chain.

So a head for end 1 on a drop points at the child, and one for end 0 sits where the drop leaves the joining line. A head on the stem below a box, for either end or both, sits at the box.

### With a shadow

Arrowheads take their line's shadow: a copy of the head, filled in the copy's colour, for each of the line's copies, moved as the line's end is. So a connector's frame copies don't move along the end's piece.

## Evidence

- **Rows:** measured on all the row-style charts in the goldens. In `Connectors/Co6` the top joining line splits at 629, midway between the first and last top boxes' centres, though the first box's subtree reaches further left.
- **Columns at the top:** `Samples/Generated/Connector/Column…`.
- **Segment numbers:** measured by turning each segment's line off in turn, on rows of one to four children, on groups of three (column, pairs, text list) and five (fours), and on two co-managers.
- **Pens:** measured by giving each entry its own thickness and style.
- **Patterns:** the line painter is at `0x42C754`. Straight lines were measured on dashed and dotted borders; sloped ones with dashes and dots 1 to 12 wide on 66 slopes.
- **Line shadows:** every type with offsets (1, 1), (3, 2), (−2, 1) and (0, −3) on `Lots.opx`, and on `OPS/3DGOLD.OPS` (a raised frame of 1: white left, dark grey right). Connectors: every type and three offset pairs on connectors bottom to bottom, top to top, left to right and bottom to left between boxes in a row. Drawn lines: horizontal, vertical and diagonal.
- **Arrowheads:** the shape was read from `0x458126`, and seen by adding the records to lines and connectors the program drew. Measured on horizontal and vertical lines with pens 1 to 12, on 34 sloped lines, and on 400 random diagonal lines (1 to 600 each way, pens 1 to 12, either diagonal, heads at one or both ends). Every head and line matched, so no slope has yet needed more than the 10⁻⁹ tolerance.
- **Arrowheads on a group's lines:** read from the segment painter `0x433DEB`, which tests the segment's flags 1 and 2 (clipped at its start and end) and 8 and `0x10` (the record's ends 0 and 1, which the open sets from `0x0094`), the group's line count (`+0x98`) and style, and whether the parent entry's box is below 0. `Generated/Lines/ArrowDrops` (end 1 on the three drops of `Lots.opx`'s top boxes: heads at 86 with tips on the boxes, the drops ending at 84), `ArrowDropsUp` (end 0 on the first and last: heads at 63, the drops starting at 65) and `ArrowStem` (both ends of the line down from the middle top box to its pairs: one head, its tip at 124 on the box, the line starting at 126). Every sample with arrowheads set at random on its segments: 1,694 charts (`ChangedDrawing_MatchesTheProgram`, [drawing](drawing.md#evidence)).
- **Line shadows on a group's lines:** `Generated/Lines/ShadowDrop`, `ShadowBlock`, `ShadowRaisedFrame` and `ShadowSunkenFrame` set the canvas's line shadow, which every group's lines take, 3 down and 2 right.
- **Arrowhead shadows:** every type and three offset pairs on heads at one and both ends of a drawn line and of a connector. `Generated/Arrow/LineShadow…` and `ConnectorShadow…` keep a drop, a block and a raised frame.
