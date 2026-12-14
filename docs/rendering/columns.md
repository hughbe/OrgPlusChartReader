# Columns, pairs and fours

[Layout styles](../format/layout-styles.md) 2, 3 and 4 hang a group's boxes beside vertical lines. The program lays all of them out with one routine. [Text lists and stacks](lists-and-stacks.md) and [assistants](assistants-and-co-managers.md) build on the same rules.

| Style | Boxes a row | Lines |
|---|---|---|
| 2 column | one | one line, every box to its right |
| 3 pairs | two | one line, a box on each side |
| 4 fours | four | two lines, a box on each side of each |
| 12, 16, 22 ([Org Plus](#the-org-plus-columns)) | one | one line, the boxes on one side of it |

## What they share

### Rows of boxes

- The first row starts where a row-style group's boxes would ([levels](rows.md#levels)).
- Each further row starts below the lowest reach of the row above's **subtrees**: `0x0054` offset 16 + *o* below it. That is 16 with the defaults.

So a box's whole subtree comes before its next sibling.

### Spacing

When boxes' borders differ, each counts its own: the next row starts offset 16 below the lowest outline above, each box of the row above and of its subtree counting its reach's bottom + its own ⌊*o*/2⌋, and the next box's reach starts its own ⌊*o*/2⌋ below that. So a box with a thick border keeps more room above and below it than its neighbours. Across, the same holds for how far a box's subtree must stay from the line ([subtrees and the line](#subtrees-and-the-line)): each box counts its own border.

### Lines

Each line comes down from the parent's outline bottom, or for fours from the joining line. It joins each box at its middle with a short horizontal **branch**.

A box's near edge (its outline) is `0x0054` offset 14 + *o*/2 from its line. That is the **near gap**: 23 with the defaults.

### Branches

Every branch of a line ends where the last box's does: at its outline, as far from the boxes' common side as its border puts it, whatever the border of the box it meets.

### Subtrees and the line

**A box's subtree may not cross its line where the line runs.** The column moves out until nothing in its subtrees, at the heights the line runs, is nearer the line than the near gap. Lower down, past the line's last box, a subtree may spread under a neighbour.

### Packing against other columns

- **Bands.** Subtrees are packed against each other in horizontal bands, at the heights their boxes and lines really are, not by tree depth. The subtrees on the two sides of a line are packed against each other band by band, as a row's are.
- **A box right of a line that has groups below it** also clears the whole subtree to its left in its row, by offset 14 + *o*, over the heights from its own top down to the bottom of its own subtree: what of the subtree beside it hangs lower doesn't count. A childless one clears only what is at its own height. In pairs every right box does this; in [fours](#fours-style-4) only the group's last box.
- **Blocks.** To what is beside them, each side of a pairs group, and the boxes of a column, count as a block, from the first box's top, as far out as their subtrees reach at the heights the line runs. A pairs side's block runs down to the lowest of those subtrees: a subtree hanging below where the line ends doesn't make it longer. A column's runs on down to the bottom of all its subtrees. So beside a column box whose only box below is a style 16 box, a box two levels down still stays 24 past the column box's right edge.
- A column's boxes, at their own heights, count against a neighbouring subtree wherever they overlap it vertically.

### How far a line reaches

Lines count for packing too. With *w* the line's pen width:

| Line | Counts as reaching |
|---|---|
| a column's or text list's | x + 1 − ⌊*w*/2⌋ on its left. With the usual 24 between, that is 22 from the pen's left edge. |
| a column of **one box with nothing below** | twice as far: x + 1 − 2⌊*w*/2⌋ |
| a pairs or fours line | x − 1 on both sides, whatever its pen |
| a **top-level** group's line, on its left | as a column's: x + 1 − ⌊*w*/2⌋ |
| a line with its boxes on its **left** (styles 16 and 22) | the mirror image, on its right: x − 1 + ⌊*w*/2⌋. A style 16 or 22 line to one box with nothing below reaches twice that. A style 16 line to one box **with** a group below reaches twice that only beside the boxes of a pairs, fours or trunk group one of whose boxes has a group below. Beside a row's boxes, and beside pairs and fours of boxes with nothing below, it reaches once. Below the box, down to the bottom of its subtree, it reaches twice that for anything beside it, though the line ends at the box's middle. A style 22 line reaches twice that also when its boxes are [nearer](#when-the-boxes-are-nearer). |
| a column's line (any style) **above a box whose subtree reaches behind it** | x − 1 on its far side, whatever its pen, as a pairs line does, from the line's top down to that box's top. The box is the one, of all but the last, whose subtree reaches furthest behind it towards the line; the first such when two reach as far. From that box's top down the line reaches as the rows above and below say. |
| a column's line (any style) below its last box's middle, where it ends | once, as above, down to that box's bottom, its parent's border moving its left side as [below](#how-far-a-line-reaches) says. It matters only for a column of two or more boxes, since every box of a level shares its top and bottom. |
| a style 12 line to two or more boxes that are [nearer](#when-the-boxes-are-nearer) | twice a column's, on its left: x + 1 − 2⌊*w*/2⌋. To one box, nearer as it always is, only when nothing is below it, as for a column. |
| a **top-level** line with its boxes on its left | x − 1 + 2⌊*w*/2⌋ on its right |
| the horizontal of a hung line (styles 12 and 22) | from under the parent's centre to one unit short of the line |

The last shows on the page: a top-level column or text list moves one unit left with a hairline and one right with an 8-wide pen, because the chart is centred on that reach.

**The parent's border moves a line's left side.** On its left, toward a box packed against it, a column's or text list's line counts ⌊*o*/2⌋ − 1 further right than the table says, with *o* its parent's outer border width: a unit further left with a hairline, where it is with the default border, and 3 further right with an outer width of 8. With no border it counts where the table says, not a unit further left. This holds for every row of the table that counts a column's or text list's line, but not for a top-level line, a hung line (styles 12 and 22) or style 29. So a box in a row, under a box over a column of one, stands 25, 25, 26, 27 and 28 from the next box's line, rectangle to line, when every border has an outer width of 1, 2, 4, 6 and 8.

## Column (style 2)

One line with every box to its right. The boxes' left edges line up, at the line plus the near gap, moved out as [above](#subtrees-and-the-line).

### Where the line is

Under an ordinary parent:

> line x = the parent's rectangle left + ⌊(*width* − 6*t*) ÷ 8⌋

with *width* the rectangle's width and *t* the parent's whole border width: outer + gap + inner. That is 0 for no border, 1 for a hairline, 2 for the default and 8 for a 4 + 2 + 2 double.

**A shadow widens it.** When the parent has a [shadow](reach.md#the-room-a-shadow-reserves), the room the shadow keeps on its left and on its right both count in *width*. A drop shadow 8 right adds 8, one 12 left adds 12, a flared shadow 8 across adds 16 and a tapered one nothing. The mirrored line of [style 16](#style-16) takes the same width.

With the default border that is round(width ÷ 8) − 2, halves up.

| Under | Line x |
|---|---|
| a rounded or octagonal box | the left of its outline grown by half its outer width (rounded up) on each side, + that rectangle's width ÷ 8, truncated. Or, when the shape's [corner](drawing.md#shapes) for that rectangle is larger, + the corner + 3. So a narrow box's line stays clear of its rounded or cut corner. The rectangle takes in its shadow's room on each side, in its height as in its width. |
| a [stacked](lists-and-stacks.md#stack-style-6) box | its rectangle's left + ⌊width ÷ 8⌋: the same rule applied to the rectangle shrunk by 2 on each side, whatever the border |
| a [text-list](lists-and-stacks.md#text-list-style-5) box | the box's left + ⌊its text's width ÷ 8⌋ + 1 |

### When the boxes are nearer

The boxes stand nearer the line by half the line's pen width, ⌊*w*/2⌋, when **every box of the column but the last has something below it that stays right of the box's left edge**. What the last has doesn't matter.

A column or text list below always stays inside, its line being inside the box. A row, pairs or stack does when it is narrower than the box, as under a box widened to its level's widest. A box enclosing a group ([style 19 or 33](lists-and-stacks.md#enclosed-stack-style-19)) with nothing hung below it counts its enclosure as below: it stays inside when the box is wider than the enclosure and the enclosed boxes reach less than *W* past their rectangles' *W* inside (*k* < *W*). So a wide box enclosing a box over a column is nearer under borders 1 and 14, but not under no border, nor over a single childless box, which reaches *W*. Something as wide as the box, reaching its left edge, doesn't, and nor does nothing below. What is below counts at its border's outer edge, *o* − ⌊*o*/2⌋ outside its rectangle on the left, whatever its gap and inner line: so under a border of outer width 8 a box below stays inside only when its rectangle starts at least 5 inside the box's left edge, and under one of 6, 4 inside.

A column of one box always is nearer. With the default pen that makes the gap 22 instead of 23. A single box stands 23, 22, 21, 20 and 19 from a line of pen 1, 2, 4, 6 and 8.

**Over a column, by how far it stays inside.** When what is below a box is a column (style 2, or columns that the program can [measure](#how-far-a-column-reaches)), the box lets the boxes come nearer only as far as that column's reach stays right of its outline: nearer by the least of ⌊*w*/2⌋ and that distance, over every box but the last. A box's column line stands ⌊*width*/8⌋ inside it and reaches its pen's half left of that, so a thick pen below lets the boxes come less near, and not at all once that line's drawn edge reaches the box's outline. Where that reach passes the outline, the boxes move out by as much, and nothing else below those boxes moves them. The outline is the rectangle less ⌈*o*/2⌉, a unit for a hairline.

### How far a column reaches

The program measures how far a column (style 2) reaches left, and uses that measure, not the contour it packs by, for how near the [boxes](#when-the-boxes-are-nearer) stand under it and for a [stack's frame](lists-and-stacks.md#exceptions) round it. Let x′ be where the line would stand had its boxes not come nearer. The column reaches to the furthest left of:

- for each box, the gap and ⌊*w*/2⌋ left of where that box's groups reach, by this same measure, or, when it has none, of ⌊*o*/2⌋ outside its rectangle: its outline, but under a hairline the rectangle itself;
- x′ + ⌊*w*/2⌋, half the pen inside the line;
- x′ itself, when the column is one box with groups below: beside that box the line counts in full.

It counts a column reaching right to the furthest right any box does: ⌊*o*/2⌋ past its rectangle, or what is below it, if further.

At the top level the chart's outline reaches a unit inside this measure, when it is known and no box has a hung column below, besides the line's own reach. There a group of one box below a top box that the program doesn't measure as a column, as a row of one, counts at that box's edge, ⌊*o*/2⌋ outside its rectangle, or where its groups reach by this measure if further, as it does below a [top-level style 7 or 9 stack](lists-and-stacks.md#the-line). So a top-level column or text list over a style 9 stack is centred as if it reached that far, and on a page that isn't centred starts there.

So a childless box counts ⌊*w*/2⌋ left of x′, and decides the reach unless a box's groups reach further. A column whose every box has a column below staying right of the line reaches only ⌊*w*/2⌋ inside x′. A box whose column below reaches past its outline counts the gap further. A row below a box is measured from the furthest left any of its boxes reaches, by this measure (a childless box at its outline), to the furthest right; a plain stack (style 6) from *W* left of the furthest its boxes reach, each by its rectangle or the measure of what is below it, to *W* right of the furthest its subtrees reach: its frame's lines, but where its boxes have stacks below, its right is at its frame's outline, a unit past its line under a hairline. These count toward how far the column reaches either way, and so toward the program's measure of a text list. They don't make the boxes [nearer](#when-the-boxes-are-nearer): there only columns below count, and over a row or stack the boxes stand by the [contour](#how-far-a-line-reaches). Nor does a top-level box count its row or stack so, nor an [enclosed stack](lists-and-stacks.md#enclosed-stack-style-19), which counts a row ⌊*o*/2⌋ beyond its outline. A group a box [encloses](lists-and-stacks.md#enclosed-stack-style-19) is within the box and doesn't count, on either side: a box enclosing a group and with nothing else below counts as a childless box.

**Hung and mirrored columns.** A hung column (style 12) is measured the same way, except that each of its boxes counts at its own edge, ⌊*o*/2⌋ outside its rectangle, or where its groups reach if that is further. So the measure of hung columns one under another adds up: a box over a hung column whose last box is over another counts the gap and ⌊*w*/2⌋ twice beyond its outline, 46 with the default pen, though both lines are drawn at the same x. A column whose boxes are left of its line (styles 16 and 22) is measured the same way on its right, the mirror image, and a box over such columns lets its boxes come no nearer and moves them out by it as a box over a column does.

### Overhang

What a box's subtree reaches **left of the box**, beyond what moving the column out has cleared, the program keeps clear to the left of the line instead. It does so also when what is below a box reaches at least as far left as the box itself, and at least as far as moving the column out has cleared; for a column under a parent (not hung, and with its boxes right of its line), only when what is below reaches strictly further left than the box, so a column line below that reaches exactly to the box's rectangle keeps nothing.

The kept space runs to offset 14 + ⌊*w*/2⌋ left of the leftmost [outline](page.md#centred) of the column's subtrees, with *w* the line's pen width: 23 with the default pen, whatever the borders. For a column under a parent, as above, the boxes count there at their rectangles and only what is below them at its outline. It counts when the chart is centred on the page. So a column whose box has a pairs group below it reaching 50 left of the box is centred as if the chart reached about 50 left of the line. At the top level, a box over a hung column has it reach at least a unit inside the program's [measure](#how-far-a-column-reaches) of that column: for style 12, its boxes counted where their groups reach, or a childless box at its edge, then the gap and ⌊*w*/2⌋ further, with no box over groups counted at its own edge even where that is further left; for style 22, where the groups below its boxes reach by that measure. So the kept space runs the gap and ⌊*w*/2⌋ left of that point.

It is kept clear of only:

- below the column's boxes, down to the bottom of their subtrees, by anything beside it;
- at the heights the line runs, by what is packed beside the column, pairs, fours or trunk that holds the column's parent box, not by that box's own neighbours in it. A row in between passes it on: what is packed beside the row doesn't keep it either.

So a fours or pairs column beside the column's parent box packs against the column's line, not against the kept space.

## Pairs (style 3)

The line comes down from the parent's centre.

- The first, third, fifth… boxes go to its **left**, right edges lined up the near gap from it.
- The second, fourth… go to its **right**, left edges lined up likewise.
- A group of one box puts it on the left.

### The right side can stand off further

When the group's **last** box is on the right, and its subtree below it starts well right of the box's own left, the right column is at

> the line + the larger of the near gap and (that start − the box's left + 1)

This happens with a row child centred under a wide box, and with column and text-list children, whose line starts that far in.

A column below starts where its boxes are less the near gap, so a [nearer](#when-the-boxes-are-nearer) column starts ⌊*w*/2⌋ left of its line: with the default pen the side stands a unit nearer than over a column that isn't.

Only the last box counts. With four boxes, a text list below the fourth moves the right side out and one below the second doesn't. With three boxes, the last is on the left and nothing does. The left side has no such rule.

### The last box keeps its own push

Each right box pushes the right side out as far as it needs to clear what is left of the line, and the side moves with it.

The exception is the group's last box, when it is on the right. It moves the side only by the bounding-box clearance described [above](#packing-against-other-columns). Any further push, from packing its subtree against the left side's, stays with that box alone:

- the other right boxes stay at the side;
- the last box's branch still ends at the side.

So the last box can stand a unit further right than the boxes above it, with its branch stopping a unit short of it.

The same holds in [fours](#fours-style-4), when the group's last box is right of a line below other boxes of its column (six or more boxes). Its bounding-box clearance counts the box beside it where that box would stand without its own column's push: so a subtree below the box beside that reaches *r* right of it moves the column out *r* − 22 when that is more than the near gap gives, however far the first row has pushed the column beside.

## Fours (style 4)

Two lines hang from a joining line under the parent, at the height a row's joining line would be.

The boxes go: left of the first line, right of it, left of the second, right of it, then the next row.

- The two middle columns' widest boxes are offset 14 + *o* apart (24).
- The parent is over the middle of the two middle columns: midway between the left edge of the column right of the first line and the right edge of the column left of the second, as far as each column is placed. A push that stays with the group's [last box](#the-last-box-keeps-its-own-push) doesn't count.
- Both columns of the second line keep their subtrees clear of it at the heights the **first** line runs, which reach lower than the second's when the last row has only one or two boxes. A subtree below a box in the first row can then push the second line, and the column right of it, out, and a subtree below a box right of the second line that reaches back under it moves that box out; the parent stays over the middle columns.

So with the defaults each line is 12 + its inner column's width + 23 from the parent.

**The second line is drawn short of the push.** The column right of the first line is packed out by its subtrees, and the boxes after it move out with it, but the drawn second line leaves out as much of that push as the subtree of the column's box in the last row reaches left of the box (unless that box is the group's last). So a subtree reaching 30 left of its box takes 30 off the push, wherever the push came from. Then the second line stays behind its boxes by the difference: it can run through the box left of it, or stand left of that box, with the box's branch still drawn from the line to the box's right side, clipped from there to 100 past the line. The parent still stands over the middle columns' boxes, and the chart is still packed and centred by the line where the boxes put it.

### The right columns can stand off further

As in [pairs](#the-right-side-can-stand-off-further), a box right of a line can move its column out from that line, by the same rule: to the line + the larger of the near gap and (where its subtree below starts − the box's left + 1).

Only the **last row** counts: its box right of the first line moves that column, and its box right of the second line moves the second. A box in an earlier row moves nothing, even when its subtree starts further in. The parent stands over the middle columns' boxes as moved.

### Small groups

| Boxes | Layout |
|---|---|
| one | as [pairs](#pairs-style-3) |
| two | no second line. The parent goes where it would be, a near gap right of the second box, and the joining line runs from the first line to the parent. |

### Fours beside a neighbour

- **A group whose boxes have no groups below** counts its lines as other lines do. A group of two counts the second line it doesn't draw, under the parent: a row beside it stands 46 from its second box, not 24.
- **A group with any groups below** is packed by the column routine's needs ([below](#how-the-program-does-it)), which stop at its boxes and their subtrees. A group of two then counts no second line. A group of three counts its second line, which has nothing right of it, only towards the chart's reach on the page, so a row beside it stands one unit past that line. A line above it, such as the pairs line its parent hangs from, still keeps 22 clear of that line, as of a subtree's line.

## The Org Plus columns

Three of the [Org Plus styles](../format/layout-styles.md#the-org-plus-styles) are columns. Microsoft's edition greys them out on its Styles menu but lays them out. Each is a [column](#column-style-2) with these changes.

| Style | Boxes | Line |
|---|---|---|
| 16 | left of the line, right edges lined up | from the parent, as far in from its right as style 2's is from its left |
| 12 | right of the line, left edges lined up with the **parent's** left | hung from under the parent's centre |
| 22 | left of the line, right edges lined up with the **parent's** right | hung from under the parent's centre |

Otherwise they keep the column's rules: the near gap, moving out until the subtrees clear the line, the blocks and the overhang, each on the boxes' side of the line.

### Style 16

Under a bordered parent:

> line x = the parent's rectangle right − ⌊(*width* − 6*t*) ÷ 8⌋

Under a rounded or octagonal parent, take the same grown rectangle as for [style 2](#where-the-line-is). The line is in from its right by:

- its width ÷ 8, truncated, when the shape's corner is **at least** that;
- otherwise the corner + 3.

That is the other way round from style 2, which uses the corner + 3 when the corner is the larger.

**Under a parent without a border, the line isn't mirrored.** It comes down where style 2's would, at the rectangle's left + ⌊*width* ÷ 8⌋, and the boxes still hang left of it.

### Styles 12 and 22

- A stem comes down from the parent's centre to the height a row's joining line would have (`0x0054` offset 10 + *o*/2 below the parent's outline). A horizontal joins it to the column's line, which runs from there down to the last box's middle.
- The boxes don't move with the line. In style 12 their left edges line up with the parent's left; in style 22 their right edges line up with its right, or one unit left of it when the parent's rectangle is an odd number of units wide.
- Both count the boxes' shadows as their [reach](reach.md#the-room-a-shadow-reserves): in style 12 the reaches' left edges line up. In style 22 the boxes' reach lines up with the parent's right **plus the room its shadow keeps on its left**, not on its right. So under a parent with a drop shadow 12 left, the boxes stand 12 further right than the parent; under one with a drop shadow right, their right edges line up with the parent's rectangle and the shadow is ignored. In style 12 the same parent's boxes stand 12 further left than it, and under a shadow right their left edges line up with its rectangle's.
- The line stands off from the boxes instead: the near gap, or, when the subtrees reach the heights the line runs, offset 14 + 1 beyond the furthest they reach towards it, whichever is further. That clearance is counted from the outlines of what is below, ⌊*o*/2⌋ − 1 beyond their rectangles, with *o* the outer width the box below is placed by (2 for a text list's), rather than from the rectangles: the line stands 22 + ⌊*o*/2⌋ from the rectangle of a box below that reaches furthest towards it. Where every box's groups are hung columns, which the program [measures](#how-far-a-column-reaches), the line stands the gap from that measure instead: 23 from their lines, under any border.

So the boxes of a chain of these groups stay under each other, and each line is further out than the line below it.

Below assistants, the group hangs from their silent position, at the manager's centre, and its boxes line up with the manager's edges; its stem from the silent position is drawn without a clip, as is a fours group's.

### What differs from style 2

- **Nearer.** A column whose boxes are right of the line (12) is nearer under the same condition as style 2. Its line to two or more boxes then reaches twice as far left, as style 22's does right. A column whose boxes are **left** of the line (16, 22) is nearer only when it has one box.
- **Overhang.** The space kept beyond the line runs to offset 14 + ⌊*w*/2⌋ past the furthest outline of the subtrees on the line's side, and is kept clear where it is for [style 2](#overhang). The furthest outline includes an overhang below, so a style 22 column over a style 16 column whose overhang reaches past it keeps 23 more beyond that one's.
- **How far the line reaches**, away from its boxes, is the mirror image of a column's, as the [table](#how-far-a-line-reaches) gives.
- **The stem of top-level boxes** in style 12 or 22 is the first box's centre, and that is the anchor x the program [saves](page.md#the-saved-anchor).
- Under top-level stacks and text lists, with every border and pen tried, these styles and style 2 lay out as above; what differs is in the [stacks'](lists-and-stacks.md#exceptions) own rules.

## Trunks (styles 8 and 15)

Two more [Org Plus styles](../format/layout-styles.md#the-org-plus-styles) are laid out by the column routine. A **trunk** comes down from the parent's centre, and the boxes hang in rows from a joining line across it, a drop to each box's top, as in a row.

| Style | A row | Placed as |
|---|---|---|
| 15 | two boxes, one either side of the trunk | [pairs](#pairs-style-3): the trunk is the pairs line, and every pairs rule applies |
| 8 | four boxes, two either side | the columns nearest the trunk as pairs' sides; the outer two packed against them as a row's boxes are, 24 apart with the defaults |

- **Which side.** The boxes fill the rows from the left: in style 15 the first of each pair goes left of the trunk; in style 8 the first two do. So a group of one box, or of two in style 8, has every box left of the trunk, the nearest the near gap from it, and nothing on the right.
- **The columns** line up from row to row, each side's edges towards the trunk lined up.
- **Down the page.** The first row hangs from the group's joining line as a row does. Each later row hangs from a joining line of its own, offset 16 + ⌊*o*/2⌋ below the bottom of the row above's subtrees, with *o* the outer width of the row above's boxes, and its boxes hang offset 12 + ⌊*o*/2⌋ below that line.
- **Lines.** The trunk runs from the parent's outline down to each row's joining line in turn, and stops at the last. Each row's joining line runs from its leftmost drop to its rightmost, or to the trunk, in pieces between the drops and the trunk.
- **Packing.** For packing, the trunk runs on down to the last box's middle, as a pairs line does, though it isn't drawn there. Below a parent it counts as x − ⌊*o*/2⌋, so a box packed against it stands its near gap from it. A top-level group's trunk counts as x − 1, as a pairs line does. A style 8 group of one box with groups below counts its trunk down to its joining line, and again from below the box down to the bottom of what hangs below it, but not beside the box: a neighbour's subtree beside the box may come within 12 of the trunk, but lower down stands its near gap from it.
- **Both columns clear the trunk.** In style 8, the subtrees of a side's outer column, not only its nearest, may not cross the trunk where it runs: when one reaches nearer it than the near gap, the whole side moves out. With a second row of boxes, a row under the first box then stands the near gap clear of the trunk, where with one row it would hang across it.
- **The outer right column** of style 8 clears what is placed left of the trunk by the gap more than a row's spacing, as across a line: 46 from the left side's subtrees with the defaults, where it is 24 from the right side's own and from the boxes of its row. The outer left column keeps the row's spacing.
- **The right side** of style 8 clears the left side's subtrees, and stands further out under the rules for [pairs](#the-right-side-can-stand-off-further): the group's last box on the right stands off as far as what is below it starts right of it, and a box with groups below clears the whole subtree left of the trunk in its row.

## How the program does it

The C# renderer packs by bands and adds the terms below (`PlacePairs`, `PlaceFours`). This section records what the column routine itself does, for anyone matching it more closely.

It keeps a 16-byte **needs record** per column: left need, width, an unused field, right need. Fours have three: the left column, the two middle columns as one, and the right column. Each column starts the previous one's right need + its own left need to the right of it.

- **A column's right need** is its boxes' width + 2, or the furthest its subtrees reach right at the heights the line runs, + 2.
- **A later column's left need** is 44 (twice offset 14), or the furthest its subtrees reach left of their boxes, every row but the last, + 44.
- **Or, when the group's last box is in that column**, the gap that box's subtree leaves when packed against the earlier columns with the boxes offset 14 apart: from the earlier box's right, less the box's own reach left. That packing places the earlier columns 22 apart, not 44, so the gap counts again beyond the earlier side's push.
- **In fours**, the middle columns are packed against the first in the same way, so a middle subtree that meets the first column's ends up 22 further out than it needs.

**Which side the boxes hang.** For each box the routine keeps the space it needs on its left and on its right, and places the vertical line in the gap between column groups. A single-column style puts the gap (`0x0054` offset 14, plus half the line's thickness) on the box's left when a per-style flag is set, and on its right otherwise. The flag is set for internal styles 4, 6, 12 and 13, so file styles 2 and 5 hang their boxes to the right of the line. The Org Plus single-column styles without the flag, such as internal 16, are their mirror images.

## Evidence

- Different borders: columns, pairs and deeper trees whose boxes' borders are each of 0, 1, 10, 12, 13, 14, 22 and 31, beside and below one another, within 173 charts built record by record: the rows' spacing and the branches' ends ([spacing](#spacing), [branches](#branches)).
- **Hung and mirrored columns measured:** a column, text list, stack, style 16 column and row (top-level) over a box whose hung column's last box is over another, and the same with both boxes over hung columns, styles 12 and 22, borders 0, 1, 12 and 14 (`th5_` cases, 120 charts; `Generated/Style/ColumnOverNestedHungColumns`, `TextListOverNestedHungColumns`, `StackOverHungColumnsOfHungColumns`, `MirroredColumnOverNestedHungColumns`). The column routine's measure, read at `0x4244ED`: a box's reach left and right of its rectangle at `[box+0x18]` and `[box+0x14]`, its group's at `[group+0x1c]` and `[group+0x24]`. Under a hung column of two childless boxes the box reaches 23 left; under one whose last box is over another, 46, with both lines drawn 22 left of the boxes. A box over a style 16 column counts at its own right, 23 short of which the column's line stands (`sweeps/cs_org_35`).
- **A column over an enclosing box:** a stacked box over a column of one box enclosing a stack over a column, border 12 (`th9_6_2_19`, `Generated/Style/ColumnOverEnclosingBox`): the stacked box's frame keeps 5 clear of the column's line, as for a column of one childless box.
- **How far a column reaches, and the boxes nearer over it.** In the column routine, each box's left reach (`+0x18`) gets the gap (`+0x7c`) and ⌊pen/2⌋ (`+0xa8`) added at `0x41ed1e`/`0x41ed33`. The group's contour (`0x436EB0`, called at `0x421492`, written at `0x437340`) takes, for each box but the last, the larger of that and a floor, max(gap, the furthest of those boxes' reaches) − ⌊pen/2⌋ (`0x41EF96`); the last box counts its own rectangle beside it, with the gap added when it is the group's only box in internal styles 6 and 12 (the switch at `0x437201`; 13, a text list, adds nothing), then its reach, floored the same, below it. Its group rectangle (`+0x1c`) is the furthest. Under border 12 with the default pen, a column of two boxes each over a column, reaching 20 and 19 inside x′ + gap, gets the floor 21 and reaches 21, one inside x′; a column of one such box reaches 22, x′ itself. The box over the group gets the reach base − that at `0x4244ea`, with base the line less ⌊width/8⌋. A stack of one 34-wide box over a column of one over a column of three, under borders 1, 12 and 14 (outer widths 2, 4, 8) with pens 2 to 16: the column below the root stands nearer by min(⌊*w*/2⌋, ⌊*width*/8⌋ − ⌊*w*/2⌋), 2, 2 and 1 with pens 4, 6 and 8 under border 12. With the column's first box over a column of two and a second, childless box, the column is nearer by 2, 3, 2 under border 14 with pens 4, 6, 8, and by 2, 1, 0 under border 1. Over a column of one over a column of one, with the first's reach 4 past its outline, the boxes stand 4 further out than the near gap (`test_a_column_is_only_as_near_as_the_column_below_its_box_stays_inside_it`; sample `Generated/Style/ColumnNearerOverThickColumn`). A childless box under a hairline counts from its rectangle: in a hairline stack under a box, of a box over a column of one and a box over a column of two, with pens 4, 6 and 8, the program's left reach (`+0x18`) for the stacked box over the column of two is 1 right of where measuring from the outline would put it, a unit inside the box's left edge with pen 6 (`x_1_b_b10_p` cases, 4 pens; `test_a_hairline_stack_over_columns_is_centred_by_the_programs_measure`).

- The column routine is at `0x41D011`, read and traced. The styles were measured on labelled trees built record by record, and checked on 34 random trees whose groups each have a random style (`Samples/Generated/StyledTrees`).
- **Packing.** Pairs of two with a row of three under the left box: a childless right box stands the near gap from the line, above the row, but one with a row, column or text list below clears the row (`pp_` cases in the harness test). The same holds right of a fours line: in `StyledTrees/Styled25` a childless box beside a column stands 303 from its neighbour, not 335.
- **Blocks.** Wide rows under the first or last box of pairs groups of two and four, beside a neighbour's row (`lb_`, `rb_` cases), and `Styled25` and `Styled27`.
- **Needs.** `Styled25`: the right side of a pairs group stands 152 from the line, 151 for the left side's push and 1, not 23. `Styled27` shows the fours case.
- **Fours whose second line is short.** The column connector sample with every group made fours (`Generated/Style/FoursOuterColumnClearsSecondLine`, the `conn_ColumnTopToBottom_s4_` cases): five boxes, so the second line runs only to the first row, at 274, and the first to the second row, at 570. The box right of the second line, whose fours below reach 444 left of it, stands at 2741, so they start at 2297, 23 right of the second line at 2274, though they are below its end.
- **Top-level boxes over hung columns.** A top-level column over a hung column of one box over a column of one, no border, 4-wide pens, anchored left (`Generated/Style/TopColumnOverHungColumnOverColumnOfOne`): the column's measure under the hung box is 48 and the hung column's 48 − 22 − 2 = 24; the kept space runs from a unit inside that, 25, the gap and ⌊*w*/2⌋ further, to 1, the chart's left, so the hung line is at 28; counted from the line's contour alone it would be at 26. Over a column of two (`TopColumnOverHungColumnOverColumn`) the hung box at 46 counts where its column reaches, 48, so the line is at 26, not 24. Under a style 22 box over a column, border 14, 8-wide pens (`TopColumnOverMirroredHungColumnOverColumn`), the column below reaches 27 left of the box's centre and the root's fill is at 32, not 30. All `th31_` cases with a hung column below match (1,296 charts).
- **Top-level columns measured.** Top-level columns, text lists and hung columns of one box over a style 9 stack of one box, of one over a column, and of one beside another, under borders 0, 1, 12 and 14 with pens 1, 2 and 8, centred and on pages anchored left and right (`th30_` cases, 540 charts), and over hung, mirrored, plain and text-list columns, style 9 stacks and rows (`th31_` cases, 1,296 charts). Over a row of one over a column of one, under border 14 with an 8-wide pen, the root's fill is at 593, not 591 (sample `Generated/Style/TopColumnOverRowWidePen`). With no border and an 8-wide pen a column over a style 9 stack of one starts 8 further right on a page anchored at its left, 30 rather than 22; under border 12, centred, the root's fill is at 594, not 595 (`th18_` cases). The samples are `Generated/Style/TopColumnOverStyle9Stack`, `TopTextListOverStyle9Stack` and `TopColumnOverStyle9StackWidePen`.
- **Below a top-level style 9 stack.** A top-level style 9 box over a row of one, over a row of one over a column of one or two, and over a row over a column over a column, under borders 0, 1, 4, 12, 14 and 22 with pens 1 to 12, centred and on pages anchored left and right (`th27_`, `th28_`, `th29_` cases, 804 charts). Over a column of two under border 14 the frame's left line stands 8 left of the row's box with any pen, where counting the line below the last box at its plain reach would put it 9 with an 8-wide pen. Over a column of one over a column of one, under border 14, the frame stands 8 left of the row's box with a 6-wide pen, where the line below reaches just to the middle box's rectangle, and 12 with an 8-wide pen, where it reaches 2 behind it; counting from the middle box's outline would give 11 and 13. The samples are `Generated/Style/TopStyle9StackOverRowOverColumnOfTwo`, `ColumnBelowNotBehindItsBox` and `ColumnBelowBehindItsBox`.
- **Line reach.** Pens of 1, 2, 4, 6 and 8 beside a neighbour's row, under columns of one and two boxes with and without groups below (`lw_`, `fc_` cases), and `Styled05` and `Styled18`. Pairs and fours of one to three boxes on either side of a row with each pen (`edge_` cases). Top-level: `Generated/Style/Style23` and `Style22`.
- **Column line.** Widths of 38 to 848 with every border style but one double (`0x29`), and charts with up to three boxes below the column. The program's own columns of every border style are `Generated/Border/ColumnBorder1` to `12`. Under shaped boxes: read from `0x423619`, measured with seven borders and four widths for each shape. The rectangle it sizes the corner from is the box's `+0x30`, which the measure (`SetRect` at `0x443414`) makes the text's size plus the room `0x43833A` gives on each side, the border's and the shadow's, top (`[ebp−0x5C8]`) and bottom (`[ebp−0x5C0]`) as well as left and right. 76 probes of rounded and octagonal parents of four widths over a column, with drop, block, flared and raised shadows up to 24 down or up, draw as the program does; none of them tells the height's shadow room apart. Under stacked boxes: widths of 51, 198 and 328 and borders of 0, 1, 2, 4 and 8.
- **Shadows.** The column line under a parent with a drop shadow 1 to 16 either side, at widths 91 and 280; block, tapered, flared and outline shadows; and styles 12, 16 and 22 under drop, block, flared and outline shadows on the parent only, on every box, and on no box: 123 charts, all matching. Samples: `Generated/Style/ColumnUnderDropShadowRight`, `ColumnUnderDropShadowLeft` and `ColumnUnderFlaredShadow` (the line 33, 34 and 34 in from a 274-wide rectangle, against 32 without a shadow), `OrgPlus22UnderDropShadowRight` and `OrgPlus22UnderDropShadowLeft` (the boxes' right edges at the parent's, and 12 right of it), and `OrgPlus12UnderDropShadowRight` and `OrgPlus12UnderDropShadowLeft` (their left edges at the parent's, and 12 left of it). The program saved those four with the anchor x 4 right and 6 left of the first box's centre ([the saved anchor](page.md#the-saved-anchor)).
- **Nearer boxes.** Columns of two, three and four boxes with columns, text lists, rows, pairs and stacks below different boxes, as in `Styled27`.
- **Nearer over narrower groups.** A column of two under a root, its first box widened to 233 by the second: with a row of one 36-wide box below the first, the boxes stand 22 from the line; with that row 217, 209, 203, 180, 153 or 130 wide, 22; with it 233 wide, 23. A row of two or three narrow boxes, pairs or a stack below the first box: 22. Style 12 alike, 22 and 23, its line reaching twice as far for centring, with pens 1, 2, 6 and 8; to one box over a row, with pen 6, it doesn't, as the chains `ch_*_12_*` and `pf_*_*_12_2` show. Below a column whose own subtree spreads past the box, the boxes stand where moving out puts them (`test_a_column_is_nearer_when_what_is_below_each_box_but_the_last_stays_inside_it`; samples `Generated/Style/ColumnNearerOverNarrowRow`, `Generated/Style/OrgPlus12NearerOverNarrowRow`). Found in a tree from `cs_mix_35`.
- **Standing off over a nearer column.** Pairs whose right box, widened to 233, has a column of two whose first box has a row below: the right box stands 28 from the pairs line when the row is narrower than the column's box, its column's boxes 50 right of it, and 29 when the row is as wide, with them 51 right. With a column below the first box instead, 28; with a 6-wide pen, 27 (`test_a_pairs_right_side_over_a_nearer_column_stands_off_from_where_its_boxes_less_the_near_gap_start`; sample `Generated/Style/PairsRightOverNearerColumn`).
- **Overhang.** Every border style under a column box over a row of three, of three widths: the chart's page offset moves by one or two units with the border width, as the rule says.
- **The last box's push.** A group of four with a fours group below the first box, pairs below the third and a row below the fourth (`dbl_a` in the harness experiments): the fourth box is pushed one unit further than the side. The routine's `OffsetRect` at `0x41DD45` places the last row with the fourth box at its own packed x (197), and the one at `0x41F52F` then moves the right column's other boxes only to the side (196). Checked against all the pairs, column and styled-tree charts.
- **The Org Plus columns.** The styles were set by an `0x0042` offset 12 edit on charts built by `orgharness.trees`.
- **A hung line's clearance by border:** a style 12 group under the top box, over rows (`s12_b_top`), under borders 1, 10, 12, 13, 14, 22 and 23: the line stands 23, 22, 24, 25, 26, 24 and 25 from the outline of the row box below that reaches furthest towards it (493 with border 12, 485 with border 14, beside rows at 517 and 511); with a text list below, whose boxes are placed by the default border, 23 under border 12 (`h11_140`). Style 22 mirrors it. Below assistants: style 12 and 22 groups of one to three boxes, their boxes' left edges at the manager's left, 601, the stem 646,186 to 646,235 unclipped; fours of two and three below assistants, their stems unclipped (`silstem` cases).
- **Split rows across the trunk:** a style 8 row of four, the second box over a row of one and the fourth over a group of one to five boxes of style 8, 4, 0 or 15 (`s8c`, `s8d`, `s8e` cases, 45 charts): the fourth box's subtree stands 46 from the second's (box 6 right at 554, box 7 at 600), 68 from a pairs or style 8 child left of its own trunk (its line at 532, box 7 at 577); the mirrored cases and the inner right column keep 24.
  - Trees: six of each style, 336 chains of two to four groups of styles 2, 12, 16 and 22, and 140 random trees whose groups each have a random style among 0, 2, 3, 4, 12, 16 and 22. All match the program's printed picture exactly. So do 69 more random trees of three levels whose groups are each styles 0, 2, 3, 4, 12, 16 or 22 (`c22_` charts).
  - Pens: chains of two and three groups of styles 2, 12, 16 and 22 with pens of 1 to 8, 720 charts, and 439 more trees and chains with pens of 1, 4, 6 and 8. All match.
  - Borders and shapes: 288 charts of each style under borders 0, 1, 22 and 51 with each shape, including tall, narrow shaped parents, all match. So do nested style 12, 16 and 22 groups under borders 0, 1, 10, 12, 14 and 22 and pens 1, 4 and 8, 30 charts. Over a hung group, the outer line stands 22 + ⌊*w*/2⌋ beyond the inner one whatever the border: with the default pen, 45, 46, 47 and 49 from the boxes under no border, the default, a 4-wide and an 8-wide border, as the inner line's near gap grows. Adding that to the near gap, as for style 2, put it one unit too near without a border and one to three too far under the wider ones. Under a top-level group of style 5, 18, 6, 19, 7 or 9 with a column of two of style 2, 12, 16 or 22 below it, the column's boxes leaves or over a row of two or one box, all 96 match with the default border and pen. Under borders 0, 1, 10, 14, 22 and 51 and a pen of 4, 224 charts of styles 6, 7, 9 and 19 over a column of two of style 2, 12, 16 or 22, and 96 more of style 9 under a hairline and the default border, all match.
  - The samples are `Generated/Style/OrgPlus12`, `OrgPlus16`, `OrgPlus16NoBorder`, `OrgPlus16Rounded` and `OrgPlus22`, with `OrgPlus12NoBorder` and `OrgPlus22DoubleBorder` for the hung lines' clearance and `OrgPlus12Pen8` and `OrgPlus16Pen8` for the pens.
- **Trunks.** The routine that gives a style's boxes per row (`0x4383F0`) returns 4 for internal styles 3 (file 4) and 8, 2 for 5 (file 3), 15 and 25, and 1 otherwise: styles 8 and 15 are column-routine styles, like fours and pairs.
  - Every group style 8 or 15 on the six trees of the Org Plus sweep; the same under borders 0, `0x0A`, `0x0C` and `0x16` and pens 1, 4 and 8, and mixed with styles 0, 2 and 3 above or below, on seven trees: 168 charts, all matching the program's printed picture.
  - 44 random trees of three levels whose groups are each styles 0, 2, 3, 4, 8 or 15, some with other borders or pens: all match, among them two whose fours second line is [drawn short of the push](#fours-style-4).
  - Later rows: style 15 with three boxes under borders 0, 2 and 4: the second row's line is at 307, 315 and 323, 14 + 0, 1 and 2 below the first row's bottom (293, 300 and 307).
  - The trunk as x − ⌊*o*/2⌋: style 8 under borders 0, 1 and 4, a group of two below the first box beside one below the second: the second's subtree stands 22, 23 and 24 from the first's trunk, its near gap, not x − 1 + 24.
  - The samples are `Generated/Style/OrgPlus8`, `OrgPlus15` and `OrgPlus15NoBorder`.
- **Trunks' outer columns.** A style 8 trunk of five boxes with a row of four under the first: the row's outline ends 23 short of the trunk, at 649 against 672, and the inner box 53 short; with four boxes it crosses the trunk (`test_a_trunks_outer_column_keeps_its_subtree_clear_of_the_trunk`; sample `Generated/Style/TrunkOuterColumnClearsTrunk`). Narrowed from the random tree `t815_97`.
- **Style 16 reach.** A style 16 column of one box with a group of style 0, 2, 3, 4, 5, 6, 12 or 16 below it, left of a pairs line: the box right of the pairs line stands 25 from the style 16 line every time (`test_a_style_16_line_to_one_box_reaches_twice_as_far_whatever_is_below`; sample `Generated/Style/OrgPlus16OneBoxOverRow`). Narrowed from `cs_mix_24`. With fours of two boxes with nothing below instead, the first stands 24 (`test_a_style_16_line_to_one_box_over_a_group_reaches_twice_only_for_a_column_routine_group_with_groups_below`; sample `Generated/Style/OrgPlus16OneBoxBesideFours`). The test also measures 24 beside a row of two (whether or not its boxes have groups below) and 25 beside fours of two whose first has a box below, a trunk of the same, and pairs whose second has one. Narrowed from `cs_mix_35`.
- **Style 16 reach below the box.** Pairs whose left box has a style 16 column of one box over a box, and whose right box has a row of one over a row of two or three, or over pairs: the row's first box, beside the style 16 box's child, stands 23, 25, 27 and 31 from the line with pens 1, 2, 4 and 8, which is 24 past x − 1 + 2⌊*w*/2⌋. With the row a level lower, past the bottom of the style 16 box's subtree, it comes nearer than that; with the style 16 box's subtree deeper, it doesn't (`test_a_style_16_line_to_one_box_over_a_group_reaches_twice_below_the_box`; sample `Generated/Style/OrgPlus16OneBoxBesideLowerRow`). Narrowed from `cs_mix_35`. It also settles `cs_mix_50`.
- **Style 16 overhang.** A style 16 column of one box over a row of two or three that reaches past the box, the column under one side of pairs. With pairs of one over pairs of one under the other side, the lower pairs box, beside the row, stands 47 past the row's last box: 22 + 1 past its outline, then 24. With a box beside the style 16 box itself, at the line's heights, it stands only the near gap from the pairs line. With the style 16 column under a style 12 or style 2 column, or under pairs, fours or a trunk of one, that box stands 47 past the row; under a row of one it doesn't (`test_a_style_16_overhang_is_kept_below_its_boxes_and_at_its_line_only_beyond_its_parents_group`; samples `Generated/Style/OrgPlus16OverhangBelowBox`, `Generated/Style/OrgPlus16OverhangUnderColumn`). Narrowed from `cs_mix_35` and `cs_mix_53`.
- **Style 22 overhang.** The same chart with the style 16 column under a style 22 column instead: the lower pairs box stands 70 past the row, 23 further than under style 12, though the style 22 line runs only beside the box above (`test_a_style_16_overhang_is_kept_below_its_boxes_and_at_its_line_only_beyond_its_parents_group`; sample `Generated/Style/OrgPlus16OverhangUnderStyle22`). Narrowed from a random chart.
- **Overhang beside fours.** Fours of three whose second box has a style 2 or 12 column over a row of two reaching past the column's line, the first box over a row of two: the column's box stands 46 past the first box's row, its line 24, not past the kept space (`test_a_column_overhang_is_not_kept_by_its_parents_neighbours_in_fours`; samples `Generated/Style/ColumnOverhangBesideFours`, `Generated/Style/OrgPlus12OverhangBesideFours`). Narrowed from random trees mixing styles 2, 3, 4, 12, 16 and 22 (`c22_` charts, 69 of them, all of which now match).
- **A line below its last box's middle.** A style 16 column of two beside a row starting 5 below the second box's middle, and the mirror with a style 2 column: the row stands 47 from the column's boxes, 24 from the line (`test_a_columns_line_counts_down_to_its_last_boxs_bottom`; samples `Generated/Style/OrgPlus16LineToLastBoxBottom`, `Generated/Style/ColumnLineToLastBoxBottom`). Whether it counts down to the last box's bottom or its subtree's makes no difference in any chart tried: the column's block (below) covers the rest.
- **A line above an overhanging box.** A row of two: the left box over a style 16 column of three, the first over one box, the second over a row of three reaching 60 behind it, the third a leaf; the right box over a style 16 column of one box. That box stands 23 from the column's line with pens 1, 2, 4 and 8. With the row under the last box of a column of two it stands 23, 24, 25 and 27, as usual; so it does when rows reach behind both the first and second boxes, and when the box beside is over a style 16 column whose second box starts level with the second box's top. The mirror image with style 2 or 12 columns, and the same with style 22, also give 23 at every pen (`test_a_columns_line_reaches_only_x_minus_1_above_a_box_whose_subtree_reaches_behind_it`; samples `Generated/Style/OrgPlus16LineAboveOverhang`, `Generated/Style/ColumnLineAboveOverhang`). Where a smaller reach behind an earlier box and a larger behind a later one both lie above the box beside, it is the larger one's top that counts. Narrowed from the random chart `c22_1106`.
- **A column's block.** A style 2 column of one box over one style 16 box, beside a style 16 box two levels down: that box stands 24 past the column box with pens 1 and 2, where the style 16 line alone would put it 23 and 25 past the line; with pens 4 to 8 the line's reach is further (`test_a_columns_block_runs_down_to_the_bottom_of_its_subtrees`; sample `Generated/Style/ColumnBlockToSubtreeBottom`). The same with a pairs side instead makes no difference either way.
- **Fours' middle subtrees.** Fours of five whose third box has a style 22 box below: the fourth box stands 69 past that box (46 past its line's reach); with a style 2 column 46 past its box; with four boxes, whose lines both end in the first row, 46 past the third box's own subtree (`test_a_fours_second_line_keeps_a_middle_subtree_clear_where_the_first_line_runs`; sample `Generated/Style/FoursMiddleSubtreeBelowFirstRow`).
- **Fours parent over its middle columns.** Fours of five whose second box has pairs of one below reaching 41 left of it: the parent's centre is midway between the second box's left and the third's right (`test_a_fours_parent_stands_over_its_middle_columns`; sample `Generated/Style/FoursParentOverMiddleColumns`). The same parent stays put when the third box's subtree pushes the second line out (the test above).
- **Drawn second line.** Fours of three, a row of two under the first box, under the second a box over a row of two (reaching 30 left of it): the second box is pushed 8 but the second line stands 15 from the third box, not 23; with the single box alone it stands 23 (`test_a_fours_second_line_leaves_out_what_the_last_rows_subtree_reaches_left`; sample `Generated/Style/FoursSecondLineShortOfDeepRow`). Before, the line was taken to move as far as the clipped subtree pushed it, which gives 23 here.
- **Rows and stacks below, measured.** At `0x4244EA` a box over a row of two, the first over a box, has its reach from the row's group rectangle: 30 left of its rectangle, where the row's first box's outline is, and 68 right (`colrow1` probe, default border); a 278-wide text-list box over a row of two 92-wide boxes, −34 and 244 (`tm_Generated_Style_TopTextListOverColumn_1_2`). Counting rows and plain stacks so in a column's or text list's measure, and the frame round a text list by that measure alone, leaves every chart matching: the text lists over rows and stacks of the `tj_`, `tj2_`, `tk_`, `tk2_`, `tn_` and `tu_` probes (288 charts), and the corpus. At `0x4244EA` under border 10 (a hairline), a text list's first box over a stack over a stack of a box, every box 34 wide (`Generated/Style/StackOverTextListOverStackHairline`), has *R* 35, 36 and 37 up the chain from the innermost box: each reaches a unit past the frame line of the stack below it, while the frames nest *W* apart (right lines at 640, 641 and the list's 642), so the outer stack measures a unit past its line, and the top frame's right line is at 643, not 642. With a single stack of a childless box below a list's box (`tj_10_6_*`, `tu_10_*_5_6`, 10 charts) the measure is at the line. A stack over a column whose first box is over a stack over a stack (`tx_10_*_2`, 10 charts; `Generated/Style/StackOverColumnOverStacksHairline`) has its frame's right line a unit further out for it. A stack below a list's box counts on the left from its boxes' measure too: the nested stacks there reach 3 left of the list's box (*L* 1, 2 and 3 up the chain), and counting the outer one only *W* beyond its boxes' rectangles moves the `tj2_13_6_*`, `tj2_22_6_*`, `tj2_24_6_*` and `tj_14_6_*` probes' frames a unit (13 charts). Letting a row make a column's boxes nearer moves a text list's boxes a unit (`tm_Generated_Style_TopTextListOverColumn_1_2`, 469 against the program's 470); counting it at the top level moves top-level charts under border 0 a unit (`th19_9_0_e_b0`, `th27_*`, `th28_*`, 13 charts); and in an enclosed stack it moves the frames by ⌊*o*/2⌋ (`v_19_0_*`, 37 charts).
- **Fours' last box.** Fours of six, the first box over pairs of two (pushing the first column 41), the fifth over a style 22, style 2 or row box, the sixth over one box: the second box stands 24, 26 and 23 from the first line, the fifth box's subtree reaching 23, 25 and 0 right of it, whatever is under the first box (`test_a_fours_last_box_clears_the_box_beside_as_if_unpushed`; sample `Generated/Style/FoursLastBoxClearsUnpushed`). With a row of two under the sixth box instead, packing against the style 22 line beside, the sixth box stands 30 further out than the second, which stays at the column (`test_a_fours_last_box_below_its_column_keeps_its_own_push`; sample `Generated/Style/FoursLastBoxOwnPush`). Fours of three whose second box isn't the last don't clear by bounding box at all: their second box packs against the row beside by bands.
- **Clearing down to its own subtree.** Pairs of two whose left box has a box over a row of three, and whose right box has one box below: the right box stands 23 from the line while the row, two levels down, reaches past it (`test_a_right_box_clears_the_subtree_beside_it_only_down_to_its_own`; sample `Generated/Style/PairsRightBoxOverShallowerSubtree`). Narrowed from `t815_4` and `t815_22`.
- **Fours parent.** Fours of three under the root, a row of two under the first box and one box under the second: the second box is packed 8 out, and the parent's centre is at 661, midway between 590 and 732, not 582 and 732 (`test_a_fours_parent_counts_the_first_line_moved_with_its_packed_column`; sample `Generated/Style/FoursOfThreeParentAfterPackedColumn`). Narrowed from `t815_70`.
- **A trunk of one.** Two boxes left of a trunk, the first over a style 8 group of one box over a box, the second over a row of two: the boxes stand 24 apart at 564..600 and 624..660, and the row starts at 594, 12 from the first box's trunk at 582 (`test_a_style_8_trunk_of_one_box_over_a_group_counts_only_down_to_its_joining_line`; sample `Generated/Style/TrunkOfOneBesideRow`). A group of one childless box (`u8_g_` cases) and of two (`u8_b_`) still count the trunk down to the last box's middle. Narrowed from `t815_42`. With the first box's trunk of one over a trunk of one and the second box over a box over pairs of one, the pairs box stands 23 from the first trunk two rows down, at 614 against 591, and the boxes stand 46 apart; so do rows of three and five and a style 16 column there, and a style 15 group's second row beside the box's subtree (`test_a_style_8_trunk_of_one_box_over_a_group_counts_again_below_its_box`; sample `Generated/Style/TrunkOfOneBesideLowerBox`). Narrowed from `t815_117`.
- **Fours of three below a pairs line.** Pairs of five, the third over fours of three whose last box has a box below: the pairs line is at 694 and the fours' second line at 672, and the left side's boxes stand 75 from the pairs line (`test_a_fours_of_threes_second_line_keeps_a_line_above_clear`; sample `Generated/Style/FoursOfThreeBesidePairsLine`). Narrowed from `t815_42`.
- **The second line.** Fours of three under the root, rows of 0 to 4 boxes 36 wide under the first and the second box, the third childless: the second line stands 142 right of the first, plus the push a single box under the second would get (0, 8, 38 and 68 for rows of 1 to 4 under the first), however wide the row under the second. With rows of 2 under both, the second box is packed out 38 and the line 8; with a row of 4 under the second it runs 67 inside the third box's right side. A box under the third adds its own push to the line's (`test_a_fours_second_line_leaves_out_the_push_from_its_middle_subtrees_reach_left`; sample `Generated/Style/FoursSecondLineThroughBox`). Narrowed from `t815_89`; `t815_70`, whose second line runs through its third box's middle at 1918, matches too.
- **Fours' right columns.** Groups of two, four, five, six and eight boxes with a text list or a row under a wide box right of a line, in the last row or an earlier one: the columns stand 46 apart, or 50 when that box is in the last row (`test_only_the_last_row_of_fours_moves_a_right_column_out`). Sample: `Generated/Style/FoursLastRowStandsOff`, whose second and sixth boxes stand 50 from the first and fifth, and whose fourth stands 46 from the third. Two of the five charts mixing the Org Plus columns with pairs and fours (below) differed by this before.
- **Fours beside a neighbour.** Groups of two, three, five, six and seven boxes, with and without a box below each of the first three, beside a row on either side, with pens of 1 to 8 (`edge_`, `fr_` cases).
- **The parent's border and a line's left side.** A row of two boxes, each over a column of one, under a top-level box or stack, with every border 1, `0x0A`, `0x0C`, `0x0D`, `0x0E`, `0x16`, `0x17`, `0x18`, `0x1F` or `0x33` (`tz_` and `tq_` cases, 176 charts): the first box's column box stands 25, 25, 26, 27 and 28 from the second box's line, rectangle to line, for outer widths 1, 2, 4, 6 and 8, double borders by their outer line. Counting the line at x + 1 − ⌊*w*/2⌋ instead puts 26 of them a unit or more off. The sample is `Generated/Style/LineBesideRowBoxBorder14`.
- **A hung line under a stacked box.** A style 6 stack over a style 12 column of two whose first box has a row of two below: the line stands 22, 22, 23, 26, 24 and 23 from the row's rectangle under borders 0, `0x0A`, 1, `0x0E`, `0x16` and `0x33` (outer widths 0, 1, 2, 8, 4 and 2), 22 + ⌊*o*/2⌋; under an ordinary box the same column clears the rectangles by 23 whatever the border (`test_a_hung_line_under_a_stacked_box_clears_what_is_below_by_its_outline`; sample `Generated/Style/StackOverHungColumnRow`). The same holds under stacks of styles 7, 9 and 19 and with style 22.
