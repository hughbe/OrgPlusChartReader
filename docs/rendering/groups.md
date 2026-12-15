# Groups

How the program lays out a chart, group by group: what it keeps for each group while it does, and the order the row routine works in. The other layout pages give the rules each style comes to; this one is the machinery they run on, and what the C# layout in [`Rendering/Layout`](../../Explorer/OrgPlusChartReader/Rendering/Layout) is built as.

## A group

The program keeps a block for each group: the boxes with the same parent and the same style, laid out together. A group has:

- its **internal style**, which picks the routine that lays it out: the row routine for 0, 2 and 34 (rows) and 24, 26 and 32 (chains), the column routine for the others ([rows](rows.md), [columns](columns.md));
- its **boxes**, in order, each an entry ([below](#a-box-entry)). A chain also has a last entry of its own, a silent position that stands for the box it hangs from, and is counted apart from the group's boxes;
- its **spacing**: from the parent down to the joining line, from the line down to the boxes, between boxes side by side, and between boxes one above another (`0x0054` offsets 10, 12, 14 and 16), and a stem above the row, 0 except under a chain;
- where the line from the parent comes down (the **stem**), the joining line's height, where the line starts and ends, and where the parent goes over the group: centred, over the first box, over the last, where it was, or sliding;
- its **line segments**: the stem, a drop to each box, and the joining line in pieces between the drops;
- its **contour**: the subtree's left and right sides, step by step down ([contours](contours.md)), and the rectangle they enclose, its outline.

Every position is from the group's origin: the left of its first box, the top of its row.

### A box entry

Each box's entry holds its rectangle and frame (the border it is drawn in), its middle, its border's widths and its shadow, where the line down to the group below leaves it, and how far the subtree below reaches on each side. An entry is marked hidden, a silent position, a box whose groups aren't shown, a box with groups below, a box in a stack or text list (its height is its rectangle, not its frame), a box that encloses its group, or a box with no border or shadow allowed for.

## The order of the layout

The layout starts at the top group and works down before it works across: a group's routine lays out each group below its boxes first, through the program's table of style routines, then places its own boxes and packs the subtrees. A group below is laid out only when it is stale (changed since it was last laid out) or the whole chart is being laid out again.

The gap between neighbouring subtrees beyond what their contours need is the chart's ([`0x0020`](../format/records/0x0020-page-info.md#the-gap-between-subtrees) offset 20), the same for every group, whatever its own spacing.

A group whose layout comes back asking for it is laid out again:

- **a box that encloses its group wants another width**: the group's boxes are sized again and the group laid out again, the boxes keeping their widths this time;
- **a group below slid, or a chain below changed**: the group is laid out once more, keeping the slides.

A top group that is a chain is laid out as style 25 instead.

## The row routine

The row routine lays out a group's boxes side by side, or a range of them: the column styles lay out each of their rows with it. It works in four passes.

1. **The row's height.** The tallest box, or for a staggered row (style 2) the upper and lower boxes' tallest, one above the other with the vertical gap between. Style 34 adds the gap from the line to the boxes. A chain's joining line is half way down its shortest box. A chain below a box whose size has changed is marked stale.
2. **Each box, left to right.** For each box with a group below, the group is laid out if it is stale, and then:
   - the line down leaves the box at its middle (allowing for its shadow), or for styles that hang their boxes beside a line, an eighth of the way in from the line's side, or further in past a shaped box's corner;
   - the line down to the group starts at the box's bottom;
   - the subtree's contour is packed against the row's so far, the gap between subtrees and the box's own gap apart. A group that may slide under its box slides back toward the row first, as far as its least slide;
   - the box is placed where its subtree let it go, never nearer the box before than the gap between boxes. In a staggered row the lower boxes go between the upper ones, each clear of the line out of the box before it.
   
   Each box gets its drop from the joining line, or in a chain its link from the box before it.
3. **The stem.** The parent goes over the middle of the row (its outline's middle, when the group is centred on its outline), over its first or last box, or where it was, but never nearer the row's ends than 10 inside the first and last boxes' middles. The joining line is split at the stem into one piece between each two drops.
4. **The contour's top.** The row goes on top of the contour: a step as tall as the row and as wide as its boxes, and above it the stem down from the parent's line. A staggered row's lower boxes take a step of their own, from their top. The group's outline is the rectangle the contour encloses. A group taller than 2,160 or wider than 2,880 view units is too big, as is a row whose width passes 2,880 on the way: the routine stops with error `0x67`.

If a group below slid in the second pass, the row is laid out again. One group alone slides back toward the row's middle as far as the row lets it; several slide back alike, as far as the least slid of them.

## Slips the program makes

- **Sliding back alike.** When the groups below a row slide back alike, the program tests each box for group 0 below it rather than for none, so a box with no group below has its slide moved too.

## Versions

Only the 1995 build has been read.

## Evidence

- **The routines.** The top of the layout is `0x4375BE`. It sets the gap between subtrees (the global `0x5310D0`) from its third argument, `0x0020` offset 20, and turns a top chain into style 25 at `0x437669`. The group layout is `0x421A80`, which lays a group out again on 107 (an enclosure grew: sizing again at `0x43F494`, with `0x531074` set so boxes keep their widths) and 108 (lay out again). The style table is at `0x52DE00`, filled at start-up with `0x438614` for the row styles and `0x438703` for the column styles. `0x438614` sizes a group again when `0x436AE9` asks, then calls `0x421A80` with the first box 0, the last 100 and the level top 0.
- **The row routine** is `0x421E72`. Its helpers: the room beside a box's lines `0x421DB4`, the room inside its border `0x43833A`, a box's shape `0x42B99F`, a shaped box's corner `0x42D580` (the smaller side times the shape's ratio, at most 0.4, truncated and made even upward; the program multiplies at 53-bit precision, as Windows sets the FPU), whether a box has text below its frame on a side `0x421C7C`, a segment `0x436918`, the group below a box `0x4385D2`, and the contour's top `0x4360FD`.
- **The port.** `GroupLayout.Row` in [`Rendering/Layout`](../../Explorer/OrgPlusChartReader/Rendering/Layout) is the row routine and `0x4360FD`. `RowTests` checks it against 2,375 calls of the program's routine recorded by `python -m orgharness.rows` (`Data/rows.json.gz`), as the program laid out the generated samples. Each call keeps every group block the routine read, as it read it; each group below as the routine handed it to be laid out and as it came back; and every block as the routine left it. The test lays the row out with each group below's layout taken from the recording, and compares every block byte for byte. Every call matches. A clearance one unit wider changes 93 of them, and a joining line starting one unit further in changes 2,340.
- **The spacing fields.** In the group block, `+0x78` is the gap from the parent to the joining line, `+0x84` from the line to the boxes, `+0x7C` between boxes and `+0x80` between stacked boxes: 22, 22, 22 and 14 with the defaults. `+0x70`, the stem above the row, is 0 as each group is built. Harness/ghidra/layout.h lists the block's fields.
- **The slip in sliding back.** `0x425F32` compares the group below with 0 where the loop before it, at `0x425DEF`, compares with −1.
