# Groups

How the program lays out a chart, group by group: what it keeps for each group while it does, and the order the row and column routines work in. The other layout pages give the rules each style comes to; this one is the machinery they run on, and what the C# layout in [`Rendering/Layout`](../../Explorer/OrgPlusChartReader/Rendering/Layout) is built as.

## A group

The program keeps a block for each group: the boxes with the same parent and the same style, laid out together. A group has:

- its **level**: 0 at the top, one more below each box, but the same below a chain's link, an assistants' silent position or a silent position anywhere ([shared sizes](box-size.md#shared-sizes));
- its **internal style**, which picks the routine that lays it out: the row routine for 0, 2 and 34 (rows) and 24, 26 and 32 (chains), the column routine for the others ([rows](rows.md), [columns](columns.md));
- its **boxes**, in order, each an entry ([below](#a-box-entry)). A chain also has a last entry of its own, a silent position that stands for the box it hangs from, and is counted apart from the group's boxes;
- its **spacing**: from the parent down to the joining line, from the line down to the boxes, between boxes side by side, and between boxes one above another (`0x0054` offsets 10, 12, 14 and 16), and a stem above the row, 0 except under a chain;
- where the line from the parent comes down (the **stem**), the joining line's height, where the line starts and ends, and where the parent goes over the group: centred, over the first box, over the last, where it was, or sliding;
- its **line segments**: the stem, a drop to each box, and the joining line in pieces between the drops;
- its **contour**: the subtree's left and right sides, step by step down ([contours](contours.md)), and the rectangle they enclose, its outline.

Every position is from the group's origin: the left of its first box, the top of its row.

### A box entry

Each box's entry holds its rectangle and frame (the border it is drawn in), its middle, its border's widths and its shadow, where the line down to the group below leaves it, and how far the subtree below reaches on each side. An entry is marked hidden, a silent position, a box whose groups aren't shown, a box with a chain below, a box in a stack or text list (its height is its rectangle, not its frame), a box that encloses its group, or a box with no border or shadow allowed for.

## Reading the groups

The open builds every group from the groups section before it lays anything out.

- **Defaults.** Each new box entry starts from the canvas's border (`0x0053`), box size and spacing (`0x0054`) and shadow (`0x0092`), as they stood when the group was read; a canvas without them leaves zeros, which is no border. Each line segment starts from the canvas's `0x0056`, and each group takes the canvas's line pen, colour and line shadow (`0x0056`, `0x0093`). The lengths are in the file's units, turned into view units by `0x0021`.
- **Two groups from one record.** A [`0x0041`](../format/records/0x0041-group.md) whose assistants are only some of its boxes makes two groups: its own boxes under its id, and its assistants under the second id, in style 29, with a silent position after them. A group of nothing but assistants is made as the assistants' group alone. A co-manager group gets a silent position after its boxes. A box goes to the assistants' group when its type (`0x0051` offset 2) is 2.
- **A box's records.** The records after a box apply to the entry of the box read last, in whichever group it went to. A box's `0x0054` also sets the whole group's spacing, and the group's `0x0042` sets it back to the canvas's. Boxes are numbered in the order they are read, across the chart, silent positions left out.
- **Where a group hangs.** At the next `0x0041`, or the section's end, the group is hung below its parent box. A group with assistants hangs below the assistants' silent position, and the assistants below the parent box. The parent box is the first entry of the parent group whose number (`0x0050`) matches; an entry numbered 0 before it refuses the chart, and so does a parent box not found. A group below a chain (style 34) hangs from the chain's last entry.
- **Depth and level.** A hung group is one deeper than its parent group, and one level below it, or on the same level when the parent box is in a group that allows a silent position anywhere, or is the assistants' silent position. Its boxes are counted in their levels' [shared sizes](box-size.md#shared-sizes) as it is hung. The top group is never hung, so its boxes aren't counted. Each box counts in the depth of the subtree below it, and each group in the depth of its contour.
- **Anchored drawing objects.** Each drawing object anchored to a box (`0x0097`) is counted on the box's entry.
- **Template 0.** In a chart Microsoft's edition wrote, every box but a silent position then takes template 0 ([text](text.md#which-lines-a-box-has)).

The program refuses the chart when a group has no boxes, a box's record comes before any box, a group has more boxes than its `0x0041` says, a silent position stands where the group allows none (a silent position may be last in styles 23 to 26, 28, 29, 32, 33 and 34, and anywhere in a group that allows one anywhere), or groups would hang more than 50 deep.

## The order of the layout

The layout starts at the top group and works down before it works across: a group's routine lays out each group below its boxes first, through the program's table of style routines, then places its own boxes and packs the subtrees. A group below is laid out only when it is stale (changed since it was last laid out) or the whole chart is being laid out again.

The gap between neighbouring subtrees beyond what their contours need is the chart's ([`0x0020`](../format/records/0x0020-page-info.md#the-gap-between-subtrees) offset 20), the same for every group, whatever its own spacing.

A group whose layout comes back asking for it is laid out again:

- **a box that encloses its group wants another width**: the group's boxes are sized again and the group laid out again, the boxes keeping their widths this time;
- **a group below slid, or a chain below changed**: the group is laid out once more, keeping the slides.

A top group that is a chain is laid out as style 25 instead.

The program's table of style routines has one for each style the layout knows: the row routine for 0, 1, 2, 24, 26, 32 and 34, and the column routine for 3, 4, 5, 6, 8, 9, 12 to 16, 18, 19, 22, 23, 25, 28, 29 and 33. A group of any other style has no routine, and the program crashes when it lays the group out. Before laying a group out, each routine marks the boxes that go in or out of a stack to be measured again, and sizes them first when there are any.

## The row routine

The row routine lays out a group's boxes side by side, or a range of them: the column styles lay out each of their rows with it. It works in four passes.

1. **The row's height.** The tallest box, or for a staggered row (style 2) the upper and lower boxes' tallest, one above the other with the vertical gap between. Style 34 adds the gap from the line to the boxes. A chain's joining line is half way down its shortest box. A chain below a box whose size has changed is marked stale.
2. **Each box, left to right.** For each box with a group below, the group is laid out if it is stale, and then:
   - the line down leaves the box at its middle (allowing for its shadow), or for styles that hang their boxes beside a line, an eighth of the way in from the line's side, or further in past a shaped box's corner;
   - the line down to the group starts at the box's bottom;
   - the subtree's contour is packed against the row's so far, the gap between subtrees and the box's own gap apart. A group that may slide under its box slides back toward the row first, as far as its least slide;
   - the box is placed where its subtree let it go, never nearer the box before than the gap between boxes. In a staggered row the lower boxes go between the upper ones, each clear of the line out of the box before it.
   
   Each box gets its drop from the joining line, or in a chain its link from the box before it.
3. **The stem.** The parent goes over the middle of the row (its outline's middle, for a row or staggered row at level 1, below a top-level box), over its first or last box, or where it was, but never nearer the row's ends than 10 inside the first and last boxes' middles. The joining line is split at the stem into one piece between each two drops.
4. **The contour's top.** The row goes on top of the contour: a step as tall as the row and as wide as its boxes, and above it the stem down from the parent's line. A staggered row's lower boxes take a step of their own, from their top. The group's outline is the rectangle the contour encloses. A group taller than 2,160 or wider than 2,880 view units is too big, as is a row whose width passes 2,880 on the way: the routine stops with error `0x67`.

If a group below slid in the second pass, the row is laid out again. One group alone slides back toward the row's middle as far as the row lets it; several slide back alike, as far as the least slid of them.

## The column routine

The column routine lays out every style but the rows and chains. It takes the group's boxes a row at a time, `across` boxes to a row in up to three columns (style 3 puts one, two and one), and works in these passes.

1. **The rows, top to bottom.** Each column's boxes in a row are laid out as a row ([above](#the-row-routine)), the row's top the height so far. The next row starts the tallest of them, plus the gap between stacked boxes (a stack's or text list's own gap, `+0x88`, in styles 4, 9, 13, 14, 18 and 19), plus a trunk's line-to-box gap, below. Each row's line down ends half way down its shortest box, allowing for the shadow; a text list's at the line its entry keeps. A column longer than 2,160 view units is too big (error `0x67`).
2. **The first column.** Each row's boxes move right so that their right edges line up with the column's widest box, unless the line is on the column's left or the stack is centred; the second boxes of the rows line up the same way.
3. **The column's reaches.** For each column, how far its subtrees reach left and right, and between columns twice the gap between boxes. A single column's line stands the gap between boxes right of its widest box, or left of it for styles 4, 6, 12 and 13, half the line's thickness and the line's shadow further out.
4. **The other columns**, moved right of the ones before by those reaches, and the lines into their boxes. A short last row's boxes stay at least twice the gap between boxes clear of the box before them.
5. **The stem.** Over a single column's line; between two columns, the gap right of the first column (and for one row, at least the gap right of its widest box); over the middle column of style 3; centred over the column in styles 12 and 22; at the middle of a centred stack.
6. **The contour.** For a column, a step for each row, from its top to the next row's, as wide as the row's first subtree reaches and out to the line on its side; the last row's step reaches only its boxes when nothing hangs below them. Steps of the same reach run together. A stack's contour is one step, its frame. The row's top goes on above, as in the row routine. A group taller or wider than 2,880 is too big.
7. **A centred stack's boxes** stand in its frame by their alignment: left, right, or centred on their subtree.

A chain's column (styles 23, 25, 28, 29 and 33) ends with its link, the silent entry after its boxes: at the end of its line, or under the middle of a stack. The group below the link is then laid out if it is stale, its top set level with the column's bottom, and its contour added under the column's. An enclosed stack (19, or 28 in a chain) under a silent position has nothing to enclose it: it becomes a stack (14, or 33), and its parent's entry stops enclosing.

## Slips the program makes

- **The lines' room in a single column.** The line from a single column into each box allows for the room beside the last box's lines, not the box's own.
- **Adding a group's contour under a chain.** On the left side, a step that no longer fits is folded into the last step with that step's height replaced, not added to.
- **A style 33 group with no link.** An ordinary group given style 33 has no link after its boxes, but the column routine sets one up all the same: it takes the entry past the last, at the offset in the dword after the group's entry offsets, zeroes its rectangle, frame, line and middle wherever that lands (in the refused chart recorded, the group's own style and error object), and then fails to find the group the non-entry names. That failure (error 11) refuses the chart. The C# layout stops with the same error and doesn't copy the stray writes.
- **Sliding back alike.** When the groups below a row slide back alike, the program tests each box for group 0 below it rather than for none, so a box with no group below has its slide moved too.

## Versions

Only the 1995 build has been read.

## Evidence

- **Reading the groups.** The canvas reader is `0x48CA3B`: it copies the canvas's `0x0053` to `0x52DD60`, `0x0054` to `0x52DD90` and `0x0092` to `0x52DDB0`, applies `0x0056` to the segment template at `0x52DD70` and the pen and colour at `0x531654` and `0x531658`, and `0x0093` to the line shadow at `0x52DD40`. The groups reader is `0x48DE5F`, its handlers dispatched at `0x48E9CF` (Ghidra loses the table at `0x48EA23`). `0x4957A4` makes a group, its second argument choosing the assistants'; `0x495E7E` reads `0x0042` into both groups, `0x495F50` sets the spacing, `0x496B97` reads a box, `0x496232` a border, `0x49607A` a shadow, `0x496A28` a box size, `0x496A63` a line, `0x491548` a lines section. `0x48DD1C` finds the parent entry, and `0x496E3B` hangs the group through `0x4281FA`, which grows the depths (`0x427C9D`), the segments (`0x42799D`) and sets depth and level (`0x427FCA`), counting each box in its level (`0x419A8B`). `0x492054` reads an anchor and `0x491F42` counts it. `0x49C325` gives template 0. `GroupReader` is these routines. `OpenedTests` checks it against the group blocks and the table of levels the program held when the open first sized the boxes, recorded by `python -m orgharness.opened` (`Data/opened.json.gz`) for 841 sample charts with 2,166 groups. The two samples left out are refused before then, for their pictures. Every block and table matches byte for byte.
- **The style table** is filled at `0x4C46A8`. `0x438703` relists the boxes with `0x436A37` for the stacking styles (4, 9, 13, 14, 18, 19, 28, 33) and `0x436AE9` for the others. `PassTests` runs the whole layout from the top, `GroupLayout.LayOut`, against 761 calls of `0x4375BE` recorded by `python -m orgharness.passes` (`Data/passes.json.gz`), the measure of each box taken from the recording: 669 from the samples and 92 more from 21,462 corpus and probe charts for new branches. Every group block and table of levels matches.

- **The routines.** The top of the layout is `0x4375BE`. It sets the gap between subtrees (the global `0x5310D0`) from its third argument, `0x0020` offset 20, and turns a top chain into style 25 at `0x437669`. The group layout is `0x421A80`, which lays a group out again on 107 (an enclosure grew: sizing again at `0x43F494`, with `0x531074` set so boxes keep their widths) and 108 (lay out again), and first, for a group with no object to report, when `0x4374AB` finds a level of the document waiting to be sized. Every retry passes the same boxes and level top, not forced (`0x421B23`, `0x421B8F`, `0x421BCE`, `0x421C3A`); Ghidra's decompilation shows the last retry with other arguments, which the disassembly doesn't bear out. `GroupLayout.LayOutRows` is this routine, with the sizing left to a subclass. The style table is at `0x52DE00`, filled at start-up with `0x438614` for the row styles and `0x438703` for the column styles. `0x438614` sizes a group again when `0x436AE9` asks, then calls `0x421A80` with the first box 0, the last 100 and the level top 0.
- **The row routine** is `0x421E72`. Its helpers: the room beside a box's lines `0x421DB4`, the room inside its border `0x43833A`, a box's shape `0x42B99F`, a shaped box's corner `0x42D580` (the smaller side times the shape's ratio, at most 0.4, truncated and made even upward; the program multiplies at 53-bit precision, as Windows sets the FPU), whether a box has text below its frame on a side `0x421C7C`, a segment `0x436918`, the group below a box `0x4385D2`, and the contour's top `0x4360FD`.
- **The port.** `GroupLayout.Row` in [`Rendering/Layout`](../../Explorer/OrgPlusChartReader/Rendering/Layout) is the row routine and `0x4360FD`. `RowTests` checks it against 2,423 calls of the program's routine recorded by `python -m orgharness.rows` (`Data/rows.json.gz`): the 2,375 the generated samples make, and 48 more from 24,303 probe and corpus charts, each taking a branch of the routine no call before it took (1,016 branches in all). Each call keeps every group block the routine read, as it read it; each group below as the routine handed it to be laid out and as it came back, what that layout returned, and the bytes it changed in other blocks (a column's layout clears its parent's entry's enclosing when it opens an enclosed stack); and every block as the routine left it. The test lays the row out with each group below's layout taken from the recording, and compares every block byte for byte. Every call matches. A clearance one unit wider changes 98 of them, and a joining line starting one unit further in changes 2,386.
- **The column routine** is `0x41D011`. It calls the group layout at `0x41DA63` and `0x41DB07` for each column of a row, and ends a chain's column with `0x4216EC`, which lays out the group below through the style table at `0x421780` and adds its contour with `0x4377A6`. Its helpers: a stack's frame `0x41CDD0`, a column's contour `0x436EB0`, whether a style ends in a link `0x4384A4` (23 to 26, 28, 29, 32 and 33), and `abs` at `0x522431`. A single column's line allows for the group's line thickness (`+0xA8`) and its shadow's offset across (`+0xBC`) when it has a shadow (`+0xB0`).
- **The port of it.** `GroupLayout.Column` is the column routine, `0x4216EC`, `0x4377A6`, `0x436EB0` and `0x41CDD0`. `ColumnTests` checks it against 869 calls of the program's routine recorded by `python -m orgharness.columns` (`Data/columns.json.gz`): the 835 the generated samples make, 33 more from 24,303 probe and corpus charts that take a branch no call before them took (1,053 branches in all), and the single column of `test_a_single_columns_lines_allow_for_the_last_boxs_shadow` (style 16, the last box with a drop shadow 8 across). Each call keeps every group block the routine read, and each call it made of the group layout or the style table, with the block it handed over, what came back and every byte that call changed in other blocks. The test takes those calls from the recording, checks the block handed to each, and compares every block at the end byte for byte. Every call matches but the refused one ([above](#slips-the-program-makes)), whose result matches. A line down one unit lower changes 793 of the calls, a row's line one unit lower 409, a single column's reach one unit wider 43, its line kept further from the boxes 60; and taking each box's own line room instead of the last box's changes the call with the shadowed last box.
- **The spacing fields.** In the group block, `+0x78` is the gap from the parent to the joining line, `+0x84` from the line to the boxes, `+0x7C` between boxes and `+0x80` between stacked boxes: 22, 22, 22 and 14 with the defaults. `+0x70`, the stem above the row, is 0 as each group is built. Harness/ghidra/layout.h lists the block's fields.
- **The slip in sliding back.** `0x425F32` compares the group below with 0 where the loop before it, at `0x425DEF`, compares with −1.
