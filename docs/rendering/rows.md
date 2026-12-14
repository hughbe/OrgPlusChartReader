# Rows

The default arrangement, [layout style](../format/layout-styles.md) 0: a group's boxes side by side under a horizontal joining line. This page also covers how far below its parent any group starts.

## Levels

Below each parent:

| | Distance |
|---|---|
| the **joining line** | `0x0054` offset 10 + the group's `0x0042` offset 6 + *o*/2 below the bottom of the parent's reach |
| the group's boxes | `0x0054` offset 12 + *o*/2 below the joining line, measured to their outlines, plus their own shadow's room above |

With the defaults a box's children start 46 below its outline.

Both gaps, and the gap between boxes (offset 14), are the **group's**: those of the last of its boxes with a `0x0054` of its own, or the canvas's when none has one ([how a box's record sets them](../format/records/0x0054-box-layout.md#a-boxs-record-sets-its-groups-spacing)). A group's spacing is never its parent's. The program writes 0 at offset 10 for assistants, which is why they [hang closer](assistants-and-co-managers.md#assistants).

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

## Silent positions

OrgPlus 4 puts [silent positions](../format/structure.md#silent-positions) in an ordinary group, one with [`0x0041`](../format/records/0x0041-group.md) offset 14 set: a box that isn't drawn, holding a place in the row with groups below it. The 1995 build lays it out as a box of no width or height:

- **Down the page** it stands on its line, offset 12 below the joining line, with no outline. Its groups hang from the lowest outline of the row's boxes, where their lines start (the reach's bottom + ⌊*o*/2⌋), or from the silent position itself when the row has nothing else: offset 10 below that, with nothing added for its own border.
- **Across**, it is packed as a box with its record's border, but what it occupies is its line, from the joining line down to its first group's joining line, counted as a [staggered row's drop](#packing-1) is: *x* ± (⌊*o*/2⌋ − the even outer width). With the defaults that puts its line 23 from each neighbour's outline.
- **The outline** the chart is [centred](page.md#centred) by counts it from a unit right of its line, as a top-level text list of one box. A parent that isn't top-level, centred over its row, counts it at its line.
- **A column below it** (style 2) leaves from its line, which has no border, and is drawn on from it unclipped. Down to the bottom of the silent position's row the column's line counts in packing as the silent position's own line does.
- **Beside its neighbours, a column below it is packed box by box.** On its right, each box but the last counts from its own top to the next box's, as far as its subtree reaches; the last box counts its rectangle, then, below it, as far as its subtree reaches. On its left it counts a unit right of its line, from its first box's top down to the bottom of its subtrees. So the next silent position's line stands 24 from a subtree beside its own line, but 23 from one beside the box below it, and a subtree hanging below the column's last box still counts.

Its border counts nowhere else. A row below a silent position is centred as one under a top-level box when the silent position's parent is one, as [under the assistants' silent position](assistants-and-co-managers.md#the-silent-position-and-what-hangs-from-it).

### In a column

A silent position can stand in a column (style 2) or fours (style 4) as one of its boxes:

- **Down the page** it takes a row of its own, with no height: offset 16 below the outline of the row above (the reach's bottom + ⌊*o*/2⌋ of the lowest box), or below what hangs from a silent position above. The next box stands offset 16 below it, or below what hangs from it, as below an outline.
- **Across**, it counts a unit short of nothing on each side: it stands a unit nearer its line than a box's edge, and two such units narrow the middle of fours.
- **Its branch**, and every other branch in that column, ends where the last box's does, whatever their borders. A silent position last in the column ends them a unit short of the boxes' edge.

## Evidence

- **A top-level parent over its row's outline:** a row whose first box is over hung columns one under another and whose last box is a leaf, the last box wide enough that the 10-unit limit doesn't hold the parent, under borders 0, 1, 10, 12, 14, 22 and 24 and pens 1 to 8 (`th13_` cases, 336 charts): the parent is at the floor of the middle of the outline. Under border 14 it stands 13 right of the first box's centre where the packing contour would put it at 11 (`Generated/Style/RowOverNestedHungColumnsBorder14`).
- Measured with the default style on the program-written samples and 26 random trees.
- The two centring cases show in the random trees. In `Trees/Tree27`, box 3's children run from 534 to 2055, but one child's own children reach out to 393. Box 3 is centred over 534..2055, while the top-level box above it is centred over 393..2055. In `Trees/Tree02` the line from box 2 comes down at 1434, the middle of its children's row (955..1914), not of their subtrees (533..1914).
- Space before a box: `Samples/Generated/Layout/SpaceBefore`. `0x0051` offset 24 does nothing.
- **Silent positions:** groups built record by record (`orgharness.trees`, a child written `"S"`) with OrgPlus 4's silent-position record (`0x0054` 0 × 0, offset 10 22, offset 12 0, as in `Acme Computers.opx`): a silent position between two boxes (`Generated/Structure/SilentPosition`: the boxes from 161 to 212, the line at 160, its box at 258, its line at 612, 50 right of the first box's centre and 49 left of the second's), two silent positions alone (`SilentPositions`: their groups' joining line at 182, 22 below the row's), one with nothing below at the chart's left end (`SilentPositionAlone`), a column below one (`SilentPositionColumn`), a box of three lines beside one, a box with children beside one, nested silent positions, offset 12 at 10 and 22, and columns of silent positions packed against a deep column (21 charts, `test_silent_position_stands_in_its_row`, `test_column_below_silent_position_leaves_its_line`). Unknown style 13 lays the same row out as style 0.
- **Centring under a silent position:** two silent positions, or one beside a box, the first over a box with four children beside a box, under the top box and under a box below it (4 charts). Under the top box the row below the silent position is centred over its subtrees, below it over the row.
- **Packing a column below a silent position:** two silent positions in a row, the first over a column of one to four boxes with a column of one or two boxes below one of them, the second over a column of three, over a box with a column of three below it, or over a box with one box below it (60 charts, `test_column_below_silent_position_is_packed_box_by_box`). Over a box with a column below, the second's line stands 23 from the reaching subtree's outline, 24 when that subtree is below the first box of a longer column. Over a column, 24. In `sgap5`'s six deeper charts a column of two below the last box, which hangs below everything of the second silent position's subtree, still holds its line 23 off.
- **A silent position in a column:** a column of a box, a silent position and a box, under borders 0, 1, 10, 12, 13, 14, 22 and 31 on every box, the box above or the box below (24 charts), and columns and fours with a silent position first, between boxes or last, with and without a subtree below it (`Generated/Structure/SilentPositionInColumn`, `test_silent_position_takes_a_row_of_a_column`). With the default border the silent position's branch is at 324, 15 below the box above's outline at 309, and the next box's outline at 339. In fours of two boxes and a silent position, the lines are 263 apart where boxes would put them 265.
- Stem position: measured on a group of three. Org Plus offers stems 1 and 2 as style variants: commands 340 and 350, which aren't on Microsoft's menu, apply style 0 with stems 1 and 2, and 342 and 352 do the same for style 1.
- The row routine is at `0x421E72`.
- Staggered rows: 196 charts built record by record and laid out by the program. They cover eight tree shapes with borders 0, 10, 12 and 22, pens 1, 4 and 8, the rows above or below in styles 0, 2 and 3, and taller boxes. They also cover the first box's groups in each style 0–22, with one to three boxes, narrow and wide. All match. Where every other group is a stack (style 6), the frame takes in the outline point ([stacks](lists-and-stacks.md#exceptions)). The levels and the near gap from the drops hold for borders 0, 10, 12 and 22: 14 and 22, 15 and 22, 18 and 24, 18 and 24 drawn. A hairline's drop is 23 right of the box on its left and 22 left of the box on its right. In `Generated/Style/OrgPlus1`, the third box is 23 right of the second's drop and the fourth's drop 23 right of the third box. The second box stands further out, because its children clear the first's.
- The outline: read where pagination centres the chart (the hook at `0x4D2FAE`). With the first box's groups a row, it is the box's left edge less 140 for a box 276 wide, 47 for one 91 wide, and 137, 138, 143 and 147 for borders 0, 10, 12 and 22. With a style 16 column below a box 276 wide it is 245, and with a column (style 2) the column's own reach is further left. `Generated/Style/OrgPlus1Columns` has a column under each box.
- An upper box enclosing a group: with the default border its fill ends at 265 and the lower box's fill starts at 281; under borders 0x0C, 0x0E and 0x33 the lower box stands 4, 8 and 12 higher than the box's rectangle would put it (`tv_` cases in [enclosed stacks](lists-and-stacks.md#evidence)). `Generated/Style/EnclosedInStaggeredRow`.
