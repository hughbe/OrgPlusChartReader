# What a box occupies

A box's rectangle isn't what the layout packs. The border is drawn around the rectangle, and a shadow reserves room beside it. The layout works with the result, which these pages call the box's **reach**.

## The rectangle

The rectangle is centred on the box's centre x, with its left at centre − ⌊width / 2⌋.

## The drawn outline

A border is an outer line of width *o* and, for a double border, a gap and an inner line ([border styles](../format/records/0x0053-border.md#border-style)). It is drawn around the rectangle:

| Side | The outline reaches outside the rectangle by |
|---|---|
| left, top | *o* − ⌊*o*/2⌋ (+ gap + inner) |
| right, bottom | ⌊*o*/2⌋ (+ gap + inner) |

A box with no border (style 0) is painted to its rectangle.

## What it counts as reaching

**For packing and levels, a box counts as reaching *o* − ⌊*o*/2⌋ on every side.** The [page](page.md#centred) is centred on the program's outline instead, which counts the whole border.

Only an odd width tells this apart from the drawn outline, and only the hairline (1) is odd. A hairline box counts as reaching 1 below and right of its rectangle, though its outline is drawn at the rectangle's right and bottom.

What follows from it:

| Rule | With the defaults |
|---|---|
| boxes in a row are `0x0054` offset 14 + 2⌊*o*/2⌋ apart, reach to reach; boxes with different borders offset 14 + each one's ⌊*o*/2⌋ | 23 between hairline outlines, 24 between 1 point ones, 25 between a 1 point and a 2 point one |
| boxes one under another in a column are offset 16 + 2⌊*o*/2⌋ apart; with different borders, offset 16 + ⌊*o*/2⌋ of the lowest box above, its subtree's included, and of the box below ([columns](columns.md#spacing)) | |
| a box's middle, where a line meets it from the side, is the middle of its reach | a hairline box's is half a unit lower than its outline's |
| a stack's frame starts offset 12 + ⌊*o*/2⌋ below its joining line | |
| a stack's frame below a box is packed in a row, and beside a column's line, as a box is: a hairline frame counts as reaching 1 past its right line | 23 between hairline frames |

**Boxes with different borders are packed outline to outline.** Each box counts its own ⌊*o*/2⌋: two boxes in a row are offset 14 + ⌊*o*₁/2⌋ + ⌊*o*₂/2⌋ apart, reach to reach. Anything else they are packed against, such as a line, counts as the box being packed does.

A stack measures two things to outlines instead: the gap below a stacked box's subtree, and the subtrees' right side ([stacks](lists-and-stacks.md#stack-style-6)).

## The room a shadow reserves

A box's [shadow](../format/records/0x0092-shadow.md) reserves room beside the box. With *h* and *v* its horizontal and vertical offsets:

| Shadow type | Room reserved |
|---|---|
| 0 none | none |
| 1 drop, 2 block, 9 outline | \|*h*\| on the side *h* points to, \|*v*\| on the side *v* points to |
| 3 tapered | \|*v*\| on the side *v* points to; nothing at the sides |
| 4 flared | \|*h*\| on **both** sides, \|*v*\| on the side *v* points to |
| 5 raised, 6 sunken, 7 raised frame, 8 sunken frame | \|*h*\| on both sides, and \|*v*\| above and below |

The room comes from the `0x0092` alone. The border's [shadow summary](../format/records/0x0053-border.md#shadow-summary) makes no difference.

A shadow doesn't change the box's size.

A box with no border (style 0) has no shadow drawn, and its shadow reserves no room. A line from above meets it ⌊(*l* − *r*) / 2⌋ right of its centre, with *l* and *r* the room the shadow would reserve on its left and right.

## Reach

**A box's reach is its outline plus its shadow's room.** The reach, not the outline, is what boxes are packed by and what levels are spaced by. The shadow's room also counts when the chart is [centred on the page](page.md#centred).

So a drop shadow of (4, 4) on every box puts 28 between neighbouring outlines instead of 24, and moves each level down by 4.

## Evidence

- The counted reach: measured on hairline rows of one box, three boxes and a deeper tree, and on hairline columns of one and three boxes, pairs and stacks, alone and in a deeper tree, with and without raised-frame shadows.
- A hairline frame's reach: [stacks](lists-and-stacks.md#exceptions), and its Evidence. Over 8,130 charts the earlier C# layout, fitted to the program's pictures, gave the same picture whether the unit is counted for every hairline frame below a box or only for one whose right a frame inside it sets.
- Different borders: rows of three boxes with the middle one's and the last one's borders each of 0, 1, 10, 12, 13, 14, 22 and 31, and columns and deeper trees mixing them (173 charts built record by record). A box with a 4-wide border stands 25 from neighbours with the default one on both sides, not 24 on one and 26 on the other.
- Shadow room: measured on a parent with three children, every box with the shadow, with offsets (4, 4), (−4, 4), (−4, −4), (8, 8), (2, 6) and (6, 2), and with the shadow on the parent only or the children only.
- Mixed borders: two-level trees of four boxes with outer widths of 2, 4, 6 and 8 in 24 combinations: every box where the program draws it.
- No border: boxes with no border and each shadow type 0 to 9 (11 charts), with drop shadows of offsets (0, 3), (3, 0), (−3, 0), (3, 3) and (5, 0) and an outline shadow (8 charts, one with a hairline for comparison), and under every style with shadows 3 either side (32 charts): no shadow is drawn, the boxes are packed and the lines meet them as above. The C# layout matches all of them but the two of style 4, where its first line is one unit right of the program's.
