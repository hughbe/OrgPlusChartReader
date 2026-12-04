# Text lists and stacks

[Layout styles](../format/layout-styles.md) 5 and 6. Both put one box per row, as a [column](columns.md#column-style-2) does, but draw the boxes differently.

## Text list (style 5)

A column of boxes drawn as text alone: no outline, no fill, no shadow.

### Which lines are shown

Only the template lines from the marker `04` to before the marker `05` ([the two markers](../format/records/0x0023-box-template.md#the-two-markers)). All of them when there are no markers.

### Size

Each box is sized to its own text. It doesn't take part in [sharing](box-size.md#shared-sizes) widths or heights.

- It has no top or bottom inset.
- Its left and right insets are one less than the template's. So it is two narrower than an ordinary box: its text + 14 with the defaults, empty or not.
- An empty box takes the stored size, less two in width.

### Place

| | |
|---|---|
| a box's left | where its branch ends |
| its text | starts 7 in, and is aligned within insets of 7 on both sides |
| the first row's top | the joining line + `0x0054` offset 12 + *o*/2 − 2 |
| the first row's text | starts 1 below that |
| the next row | starts offset 16 (14) below the previous box's subtree, with no *o* added |

A text list's box is placed as if it had the default border, *o* = 2, whatever its own: its text stands in the same place under any border. Only the ends of its lines follow its own border's outer width *o*:

- a branch ends ⌊*o*/2⌋ − 1 in from the box's left, or ⌈*o*/2⌉ − 1 in from its right;
- the line down from it starts ⌈*o*/2⌉ − 1 above its bottom.

With the default border both are 0.

### Lines

The line joins a box at its **first line shown**: the first line's top + half its height, rounding up. That is 17 for a 33-high line. For an empty box it joins at the first line's top.

### Below a text-list box

- A group below hangs from the box's bottom like any box's, from its left + ⌊width / 2⌋. So a row of one box under a text-list box reaches two left of it.
- A column below it has its line at the box's left + ⌈its text's width ÷ 8⌉, not the [usual formula](columns.md#where-the-line-is). So has a column whose boxes are left of its line (styles 16, 18 and 22): the line isn't mirrored.
- ❓ A row or column of bordered boxes under a text-list box whose border isn't the default is placed one unit off, and so is a column under a top-level text list.

## Style 18

The Org Plus mirrored text list: a text list whose boxes hang **left** of the line, as [style 16](columns.md#style-16) mirrors style 2. Everything else is as style 5: the line's place under a text-list parent, the 23 from the line to the box, the rows and the lines' ends.

## Stack (style 6)

A stack puts its boxes one under another inside a **frame**, hung from the parent by a single line.

With *o* the first box's border's outer width, and *o*′ = *o* − ⌊*o*/2⌋.

### The boxes

- A stacked box is drawn as its fill alone, without its border or shadow.
- Its rectangle has no top or bottom inset. Its text starts at its top, and at its left inset as usual.
- It shares widths with its level, taking and giving them, but not heights.
- For packing it counts as its rectangle shrunk by *o*: by ⌊*o*/2⌋ on the left and top, and the rest on the right and bottom.

### Down the page

| | Position |
|---|---|
| the frame's top line | where a row's outlines would start: `0x0054` offset 12 + ⌊*o*/2⌋ below the joining line |
| the first box's rectangle | *o*′ below the frame's top line |
| each further box | offset 16 + *o*′ below the box above, when that box has nothing below it; or offset 16 + ⌊*o*/2⌋ below the lowest reach of its subtree |
| the frame's bottom line | *o* below the lowest reach of the last subtree. It counts as the stack's lowest reach. |

The two cases for a further box differ only for a hairline.

A stacked box's own groups hang from its rectangle's bottom: their joining line is offset 10 (plus the group's drop) below it, and their lines start *o*′ above it.

### Across

**The stack's width** is found with the boxes' rectangles lined up on the left: the furthest any subtree reaches left of its box's rectangle, plus the furthest any reaches right of it.

- Each subtree is centred within that width, halves to the left.
- The parent goes over its middle, halves to the left.
- The frame's side lines are *o* outside it.

Usually one subtree reaches furthest on both sides, and the frame is *o* outside the widest subtree. When one reaches furthest left and another furthest right, the frame is wider than any subtree, and every subtree is centred in it.

Boxes beside a stack are packed against its frame's lines as against outlines: 24 from them with the defaults.

### Exceptions

- **Every box over a column or text list.** The frame is then ⌈*o*/2⌉ outside, not *o*: one nearer on each side, or two at *o* = 4. One such box among others without a column keeps *o*.
- **Hairline stacks.** The stack's width counts its subtrees' right side at their outlines, one short of their reach, when a subtree sets it. The parent still goes over the middle of the reaches.

### Drawing

- The frame is drawn as a box's border would be, along its four lines, with the **first box's border**: its width, colour and dashes. With no border there is no frame.
- The parent's line is a single line from its outline bottom to the frame's top line, at the parent's centre, with the group's pen and clip. A stacked parent's outline bottom is as [above](#down-the-page).

## Stacked spacing

`0x0054` offset 16 is the gap between boxes that a style stacks in a column. For internal styles 4, 9, 13, 14, 18, 19, 28 and 33 the program keeps a separate value for it, which offset 16 is written from and read into.

## Evidence

- **A text list's border.** Text lists of three and four boxes, every group style 5, under borders 0, `0x0A`, `0x0C` and `0x16`: the text stands where it does with the default border (`Box 2` at 505,220 under each), while the line down from the root text starts at 151, 150, 149 and 149 and the branches end at 497, 497, 499 and 499. The sample is `Generated/Style/TextListNoBorder`. With rows of bordered boxes under the text-list boxes, 4 of 8 such charts are one unit off.
- **Style 18.** Every group style 18 on the six trees of the Org Plus sweep, chains of three groups of styles 0, 2, 5, 16 and 18 with 18 among them, and style 18 under four borders: 75 charts. All match but six, the two cases that style 5 shares: a top-level text list over columns (two), and rows of bordered boxes under text-list boxes with a border other than the default (four). The sample is `Generated/Style/OrgPlus18`.
- **Text lists** were measured from the window origin and clip rectangle the program sets for each line of text. Text lists of one to three boxes with rows and columns below different boxes (`tlc_` cases), and `StyledTrees/Styled06` and `Styled36`. A box above a row in a column of several stands 25 from its line instead of 23.
- **Stacks** (internal style 14) were measured on labelled trees with borders of 0, 1, 2, 4 and 8, spacing values changed one at a time, and every other style below a stacked box, then checked on the style 6 groups of the styled trees.
- **The frame's width.** In `StyledTrees/Styled09`, a stacked box whose pairs reach 466 left of it and another whose column reaches 302 right of it make a frame 772 wide, 25 outside the widest subtree on each side. The same rule gives the 3 and 13 outside of `Styled26`, `Styled33` and `Styled34`. In the column routine (`0x41D011`), each stacked box's record holds its subtree's right and left reach from its rectangle's left (`+0x14`, `+0x18`), plus *o*. The frame's band is the largest of each (`0x420715`), and is drawn at `0x436BF7`. The frame's rectangle was traced to `0x436D89` with `emu.watch_writes`.
- **Every box over a column:** stacks of one, two and three boxes with 1 and 2 point borders.
