# Rows

The default arrangement, [layout style](../format/layout-styles.md) 0: a group's boxes side by side under a horizontal joining line. This page also covers how far below its parent any group starts.

## Levels

Below each parent:

| | Distance |
|---|---|
| the **joining line** | `0x0054` offset 10 + the group's `0x0042` offset 6 + *o*/2 below the bottom of the parent's reach |
| the group's boxes | `0x0054` offset 12 + *o*/2 below the joining line, measured to their outlines, plus their own shadow's room above |

With the defaults a box's children start 46 below its outline.

The gap above a group, offset 10, is its **first box's own**. The program writes 0 there for assistants, which is why they [hang closer](assistants-and-co-managers.md#assistants).

For the top-level boxes see [down the page](page.md#down-the-page).

## Packing

A group's boxes are placed left to right.

**Subtrees are packed row by row, not by bounding box.** Each box's whole subtree is packed against its left neighbours' subtrees: at every level, neighbouring reaches are `0x0054` offset 14 + *o* apart, where *o* is the outer border width of the box being placed. That is 24 with the defaults.

So a childless box sits right beside a neighbour whose children spread out below it.

**Space before a box.** [`0x0051`](../format/records/0x0051-box.md) offset 20 adds that much before a box along its row: 50 makes the gap 74. It does nothing before a group's first box.

## The parent's position

| Parent | Centred over |
|---|---|
| a **top-level box** | the full horizontal span of its children's subtrees: every level below it, as far as the program's [outline](page.md#centred) of them reaches |
| **any other** parent | the span of its **children's row** only. Its grandchildren and below don't count, even when they spread further. |

Then, for both:

- the parent is kept at least 10 inside the centres of its first and last child;
- a group of one box is always under its parent's centre;
- centring takes the floor of the midpoint.

The outline counts a box to its rectangle ± its whole border, ⌊*o*/2⌋ − 1 beyond where it packs, and a line to its drawn edge. So where a line is at one end of the span and a box at the other, a thick border moves the parent: with a hung column's line at the left and a box at the right under border 14 (outer width 8), the parent stands 2 further right than midway across where they pack.

## Stem position

[`0x0042`](../format/records/0x0042-group-layout.md) offset 16 moves the stem, and the parent with it.

| Value | The parent stands |
|---|---|
| 0 | centred, as above |
| 1 | over its first child, kept 10 inside that child's centre |
| 2 | over its last child, kept 10 inside that child's centre |
| `0xFFFF` | so that the stem comes down 21 units left of the last box's outline, for any number of boxes, width and gap |

With `0xFFFF` the program doesn't use the position stored at `0x0042` offset 2. It only copies it and writes it back.

## Staggered rows

Org Plus [layout style](../format/layout-styles.md#the-org-plus-styles) 1 (internal code 2) is a row whose first, third… boxes are **upper** boxes, hung from the joining line as a row's are, and whose second, fourth… boxes are **lower** boxes, a level down. A group of one box is an ordinary row.

### Levels

| | Distance |
|---|---|
| the lower boxes | `0x0054` offset 16 + *o* below the upper boxes' reach, measured to their rectangles, plus their own shadow's room above. The upper boxes' subtrees don't count. An upper box that encloses a group ([style 19](lists-and-stacks.md#enclosed-stack-style-19)) counts its own rectangle its border's whole width short: to its fill with the default border. |
| every box's groups | hung from below the lower boxes, as if each box reached as low as the lowest of them: their joining line is offset 10 + the group's drop + *o*/2 below that. Upper and lower boxes' groups start at the same height. |

With the defaults a lower box is 16 below the upper boxes.

### Packing

The subtrees are packed as a row's are, and three more things are packed against:

- each lower box's drop, from the joining line down to the box;
- each upper box's stem, down past the lower boxes to its groups' joining line;
- any other line under an upper box (a column's, a pair's), down to the bottom of the lower boxes. Below that it counts as it does under any box.

Boxes beside these lines stand the [near gap](columns.md#lines) from them, `0x0054` offset 14 + *o*/2: 23 with the defaults. So with nothing below them, the upper boxes are twice that apart, 46, and each lower box's drop is midway between its neighbours.

The parent is placed over the row as over any row.

### The outline

When the first box has groups below it, the chart's outline, which the page [centres](page.md) on, reaches further left than anything drawn: to the box's left edge − ⌊its width / 2⌋ − *o*, taking the edge and width of the rectangle as drawn. When the line down from the box leaves it some way right of where its drop meets it, as a style 16 or 18 column's line does, the point is that much further left; when left of it, that much further right. Nothing is packed against it, and the parent isn't centred on it.

## Evidence

- **A top-level parent over its row's outline:** a row whose first box is over hung columns one under another and whose last box is a leaf, the last box wide enough that the 10-unit limit doesn't hold the parent, under borders 0, 1, 10, 12, 14, 22 and 24 and pens 1 to 8 (`th13_` cases, 336 charts): the parent is at the floor of the middle of the outline. Under border 14 it stands 13 right of the first box's centre where the packing contour would put it at 11 (`Generated/Style/RowOverNestedHungColumnsBorder14`).
- Measured with the default style on the program-written samples and 26 random trees.
- The two centring cases show in the random trees. In `Trees/Tree27`, box 3's children run from 534 to 2055, but one child's own children reach out to 393. Box 3 is centred over 534..2055, while the top-level box above it is centred over 393..2055. In `Trees/Tree02` the line from box 2 comes down at 1434, the middle of its children's row (955..1914), not of their subtrees (533..1914).
- Space before a box: `Samples/Generated/Layout/SpaceBefore`. `0x0051` offset 24 does nothing.
- Stem position: measured on a group of three. Org Plus offers stems 1 and 2 as style variants: commands 340 and 350, which aren't on Microsoft's menu, apply style 0 with stems 1 and 2, and 342 and 352 do the same for style 1.
- The row routine is at `0x421E72`.
- Staggered rows: 196 charts built record by record and laid out by the program. They cover eight tree shapes with borders 0, 10, 12 and 22, pens 1, 4 and 8, the rows above or below in styles 0, 2 and 3, and taller boxes. They also cover the first box's groups in each style 0–22, with one to three boxes, narrow and wide. All match. Where every other group is a stack (style 6), the frame takes in the outline point ([stacks](lists-and-stacks.md#exceptions)). The levels and the near gap from the drops hold for borders 0, 10, 12 and 22: 14 and 22, 15 and 22, 18 and 24, 18 and 24 drawn. A hairline's drop is 23 right of the box on its left and 22 left of the box on its right. In `Generated/Style/OrgPlus1`, the third box is 23 right of the second's drop and the fourth's drop 23 right of the third box. The second box stands further out, because its children clear the first's.
- The outline: read where pagination centres the chart (the hook at `0x4D2FAE`). With the first box's groups a row, it is the box's left edge less 140 for a box 276 wide, 47 for one 91 wide, and 137, 138, 143 and 147 for borders 0, 10, 12 and 22. With a style 16 column below a box 276 wide it is 245, and with a column (style 2) the column's own reach is further left. `Generated/Style/OrgPlus1Columns` has a column under each box.
- An upper box enclosing a group: with the default border its fill ends at 265 and the lower box's fill starts at 281; under borders 0x0C, 0x0E and 0x33 the lower box stands 4, 8 and 12 higher than the box's rectangle would put it (`tv_` cases in [enclosed stacks](lists-and-stacks.md#evidence)). `Generated/Style/EnclosedInStaggeredRow`.
