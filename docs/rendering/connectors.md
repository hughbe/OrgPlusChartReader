# Connectors

A [connector](../format/records/0x0055-connector.md) is an elbow line the user drew between two boxes. The file stores the two boxes, a side of each, and three segment offsets. The route is worked out from those.

## Before routing

**The ends are ordered.** The program swaps the two ends so the higher-priority side comes first: top, then bottom, left, right, any. "Start" and "end" below mean the ends after that swap.

**Two ends on the same kind of side aren't swapped.** But the outer of them takes the first offset and the other the third. The outer is the higher top, the lower bottom, or the further left or right side. When the start is the outer, the arrowheads change ends: a head stored at the start is drawn at the end's box.

## Where an end leaves its box

A top or bottom end leaves from the middle of the outline's top or bottom. A left or right end leaves from the middle of its side. A box that [encloses a group](lists-and-stacks.md#enclosed-stack-style-19) counts only its own part, down to its divider: a bottom end leaves from the bottom of its own part's outline, and a side end from the middle of that part.

Each end runs out to a **stub**: the first offset for the start, the third for the end.

## Offsets

The three offsets go to the path's movable segments in order: a path with three gets all three, a path with two the first and second, a path with one the first.

## Routing sets the offsets

The program routes a connector each time it paints the chart, and the routing can change the stored offsets. The ends are ordered first, as in [before routing](#before-routing).

**Unset offsets.** When any offset is 0, each 0 is set to a stub worked out from the start box's group's gap from the joining line to the boxes ([`0x0054`](../format/records/0x0054-box-layout.md) offset 12): the gap and 4 when the gap is under 9, otherwise the gap less 4. The default gap of 22 gives 18. A connector the tool has just drawn is routed with all three offsets unset.

Only two pairs of sides change the offsets further: a left start with a right end, and a top start with a bottom end. Measured along the sides' direction, across for left and right and down for top and bottom:

- **Facing.** When the end box lies wholly beyond the start's side, the route turns once in the gap between them. If the two ends are within 8 of level, the route is straight and nothing changes. For a top and a bottom, the start's middle counts 4 further over when either side is taken by the box's own lines ([sides taken](#sides-taken-by-a-boxs-own-lines)). Otherwise, with half the gap between the boxes, the first offset becomes that half when the offsets were unset, and is cut to twice the half less 1 when it is at least twice the half.
- **Apart.** When the boxes don't overlap the other way, the route crosses half way between the ends, each end moved 4 towards the other when its side is taken. With that half distance, the second offset becomes it when the offsets were unset, and is cut to twice it less 1 when it is at least twice it.

Offsets the routing sets stay in the file. An edit that moves the boxes later routes the connector again from those offsets.

## Routes

### Two tops, or two bottoms

Joined across, the first offset beyond the outer of the two.

### A top and a bottom

They cross at the start's x + the middle offset. So offsets of 18, 114, 18 between a bottom at 498 and a top at 726 put the crossing at 612.

**A bottom above a top**, facing each other, is joined across the first offset below the bottom.

### A top or bottom, with a side

- When the side end is beyond the start's stub, and the start is beyond the side's stub: **one corner** joins them. From a bottom, straight down to the side's height, then across.
- Otherwise the path runs **stub to stub**: out from the start, across to the side's stub, then to the side. The side's stub is the **second** offset out here, because the path has two movable segments. When the side end itself is within the start's box across, and the route's heights meet that box, the stub is the second offset beyond the start box's side instead.

### Two sides

| Case | Route |
|---|---|
| at the same height, facing each other | one straight line |
| facing each other at different heights | they turn the first offset out from the end |
| the outer end's stub is beyond the other end's edge (outwards from it), and the other end's height is clear of the outer box | the path turns at that stub and runs in |
| the boxes are one above another | they cross between the boxes, the middle offset from the start towards the other end |
| otherwise | round below both boxes, the middle offset below the lower outline; or, when the end is higher than the start, round above them, the middle offset above the higher |

### Boxes one above another

When the boxes overlap across, a top or bottom and another that don't face each other go **round the right of both**: out to their stubs, and down or up the middle offset beyond the further right outline.

For example, offsets of 10, 30, 25 from a bottom at 404 to a bottom at 458 below it, with both boxes' right edges at 725, run 404 → 429, across at 755, then 468 → 458. The lower bottom is the outer and takes the 10.

## Sides taken by a box's own lines

A connector is moved off a side that the box's own connecting lines use.

### Which sides are taken

| The box's group's style | Sides taken |
|---|---|
| 0 rows, 1 staggered rows, 8 split rows, 15 pairs on a trunk | top |
| 3 pairs, 4 fours, 25 assistants | the left of the first, third… box; the right of the second, fourth… |
| 2 column, 5 text list, 12, 29 | left |
| 16, 18, 22, 23 | right |
| 24, 26, 32 chains of assistants | left and right |
| 34 co-managers | top and bottom |
| 6 stack, 7, 9, 19, 28, 33 | none |

A box with groups below also has its bottom taken.

### How the connector moves

- **A top or bottom end on a taken side** moves 4 along it, towards the other end. When the two boxes are one above the other, it moves to the right, the way the route goes round.
- **The start** moves so too when its box's **top** is taken, whichever side it leaves from.
- **A side end on a taken side** moves 4 towards the route's next turn, down or up.
- **A route round** from a taken start to the other kind of side (left to right) is 4 further out: lower below the boxes, higher above them.
- **A straight line to a taken side** is 4 lower at both ends.

So between two boxes in a row, two tops both move inwards, and a bottom start moves 4 towards the other box. A connector drawn **from** a column box's taken bottom stays at the middle, but one drawn **to** it moves.

## Drawing

- **Clips.** A piece that meets a box is clipped at the box's edge, with 100 to the sides and past its other end, as connecting lines are. The pieces between aren't clipped.
- **Pen.** The thickness is rounded down to even, at least 1 and at most 12 ([drawn lines](shapes.md#lines)).
- **Arrowheads** are as on [any line](connecting-lines.md#arrowheads), and the line stops one pen width short of a headed end.
- **Shadows** are as [line shadows](connecting-lines.md#connectors-and-drawn-lines).

## Evidence

- The router is `0x44FFA1`, called by `0x44F1E4` as the chart is painted, with each box's rectangle inset by its line room. The library's port is `ChartLayout.Route`, and `EditingTests` checks it on each connector case in `Data/edits.json.gz`.

- Measured on the program-written samples in `Samples/Generated/Connector`, and by setting the record's fields on every pair of sides: between boxes in rows, pairs, fours and columns, and between boxes at different levels, with offsets of 18 and with unequal ones (10, 30, 25 and 25, 7, 12).
- The program-written samples are two boxes side by side in a pairs group, and two boxes one above another in a column (`Column…`). The program refuses a drag to the lower box's top.
- Boxes one above another: all 16 pairs of sides match, with equal and unequal offsets, from the upper box and from the lower.
- The routine that marks a box's taken sides, by the group's internal style, is at `0x44EFF8`. It jumps through a table of the internal styles 0–34: an index byte per style at `0x44F119` into the cases at `0x44F0D1`. In `Connectors/Co7` a bottom start moves from 629 to 625.
- Boxes in enclosed stacks (`Generated/Connector/EnclosedLeftToLeft` and `EnclosedBottomToLeft`, and every pair of sides, both ways, on the column sample with its groups made style 19, the `conn_ColumnTopToBottom_s19_` cases): the enclosing box's outline runs 221 to 390 and its own part to 303, so a left end leaves at 262 and a bottom end at 303. From that bottom to the left of the enclosed box above it, whose left end at 485 is within the box below (483 to 740), the route runs down at 465, the second offset, 18, beyond 483; the side's own stub would be 467.
- The C# renderer matches the program on all of these (2,272 charts: the 16 pairs of sides both ways on both samples under every group style, and three sets of offsets).
