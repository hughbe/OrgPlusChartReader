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

A text list's boxes stand off their line as with the default border too, the gap + 1, whatever their own border, and less ⌊*w*/2⌋ when they are [nearer](columns.md#when-the-boxes-are-nearer). Under an ordinary box, a text list of more than one box follows the borders of what hangs below it:

- a box with something hanging below it, at the heights the line runs, stands far enough out that what is below stands its own near gap from the line, rectangle to line: the horizontal gap + ⌊*o*/2⌋, with *o* the border of the first box of the box's first group below, a text list counting as the default border. It never stands nearer the line than it would with nothing below;
- a row after a box with bordered boxes anywhere below it starts ⌊*o*/2⌋ − 1 further down.

A text list's box that [encloses a group](#enclosed-stack-style-19) is placed as an ordinary box. After another of the list's boxes it starts the vertical gap + 1 + ⌊*o*/2⌋ below that box's subtree, with *o* its own border's outer width: half the default border's for the box above and half its own, where an ordinary box after an ordinary box leaves 2⌊*o*/2⌋.

### Lines

The line joins a box at its **first line shown**: the first line's top + half its height, rounding up. That is 17 for a 33-high line. For an empty box it joins at the first line's top.

### Below a text-list box

- A group below hangs from the box's bottom like any box's, from its left + ⌊width / 2⌋. So a row of one box under a text-list box reaches two left of it.
- A column below it has its line at the box's left + ⌊its text's width ÷ 8⌋ + 1, not the [usual formula](columns.md#where-the-line-is). So has a column whose boxes are left of its line (styles 16, 18 and 22): the line isn't mirrored.
- A column hung from the parent (styles 12 and 22) under a text-list box lines its boxes up with where the box's own border would put its edge: ⌊*o*/2⌋ − 1 further in.
- A chart whose top-level group is a text list, with nothing left of its line, is centred as if a unit wider on the right ([the page](page.md#centred)).

## Style 18

The Org Plus mirrored text list: a text list whose boxes hang **left** of the line, as [style 16](columns.md#style-16) mirrors style 2. Everything else is as style 5: the line's place under a text-list parent, the 23 from the line to the box, the rows and the lines' ends.

## Stack (style 6)

A stack puts its boxes one under another inside a **frame**, hung from the parent by a single line.

With *o* the first box's border's outer width, *o*′ = *o* − ⌊*o*/2⌋, and *W* the border's whole width: its outer line, gap and inner line (*o* for a single border).

### The boxes

- A stacked box is drawn as its fill alone, without its border or shadow.
- Its rectangle has no top or bottom inset. Its text starts at its top, and at its left inset as usual.
- It shares widths with its level, taking and giving them, but not heights.
- For packing it counts as its rectangle shrunk by *o*: by ⌊*o*/2⌋ on the left and top, and the rest on the right and bottom.

### Down the page

| | Position |
|---|---|
| the frame's top line | where a row's outlines would start: `0x0054` offset 12 + ⌊*o*/2⌋ below the joining line |
| the first box's rectangle | *W* − ⌊*o*/2⌋ below the frame's top line |
| each further box | offset 16 + *o*′ below the box above, when that box has nothing below it or a stack below it; or offset 16 + ⌊*o*/2⌋ below the lowest reach of its subtree when that ends in boxes |
| the frame's bottom line | *W* below the lowest reach of the last subtree. With the frame's shadow below it, it counts as the stack's lowest reach. |

The two cases for a further box differ only for a hairline. A stack's frame below a box is measured at its line, so the box after it is spaced as after a childless box. A frame's shadow counts below its line: a stack whose last box has a shadowed stack below ends *W* below that shadow. A last subtree that ends in boxes is measured at its outline, one short of its reach for a hairline. It ends in boxes when what reaches lowest in it is a box, not a stack's frame at any depth: a stack below a row below the box counts as a frame.

Below a box in a column, a text list, pairs or fours, a stack counts down the page as a box would: at its frame's reach, not at its line, so a unit lower under a hairline. What comes after it, the next box of the column or the next row of pairs, then stands as far below the frame's bottom line as below a box's: 15 under a hairline, 16 with the default border. Anywhere else, as under a row's box, the frame counts at its line.

A stacked box's own groups hang from its rectangle's bottom: their joining line is offset 10 (plus the group's drop) below it, and their lines start *o*′ above it.

### Across

**The stack's width** is found with the boxes' rectangles lined up on the left: the furthest any subtree reaches left of its box's rectangle, plus the furthest any reaches right of it.

- Each subtree is centred within that width, halves to the left, with the exceptions below.
- The parent goes over the middle of the frame and the frame's shadow, halves to the left. Without a shadow that is the middle of the width.
- The frame's side lines are *W* outside it.

A stack's frame counts with its shadow in the subtree it hangs from, so a stack over a shadowed stack lines up and is sized by that shadow too.

Usually one subtree reaches furthest on both sides, and the frame is *W* outside the widest subtree. When one reaches furthest left and another furthest right, the frame is wider than any subtree, and every subtree is centred in it.

Boxes beside a stack are packed against its frame's lines as against outlines: 24 from them with the defaults.

### Exceptions

- **A box wider than its groups below.** A stacked box with groups below that lie within its width counts *W* narrower in all, or as much narrower as the room its groups leave it on their nearer side if that is less: ⌊·/2⌋ of it on the left and the rest on the right. That is ⌈*W*/2⌉ on each side for an even *W*; under a hairline the frame is a unit outside the box on its left and a unit inside it on its right. It counts narrower again by half its shadow's room on the left: ⌊*s*/2⌋ on the left and the rest on the right. A stack whose every box is such a box has its frame that much nearer: at the box's rectangle with the default border, and 2 outside it under a double border of 8. A childless box among them keeps the frame at *W*. The program centres the stack on the page by the narrower frame.
- **Every box over a column or text list**, directly or through a row of one box. Each box then counts as narrower as above whether or not its column reaches past it. For the frame, in style 6, the boxes count ⌊*W*/2⌋ narrower on each side and the columns ⌈*W*/2⌉, so a frame round a column that reaches furthest is ⌊*W*/2⌋ outside it; in style 19 the boxes and the columns count ⌊*o*/2⌋ narrower. Each box is then centred in the frame as if it and its columns counted ⌊*o*/2⌋ narrower, which differs only under a border with a gap and inner line, or a hairline: under a double border of 8 (outer 4) the frame's outer line is 2 outside the box, and under a border 2, 2, 8 it is 5 outside. The parent stands over the frame's middle, rounded down, with no extra unit for a hairline. One such box among others without a column keeps *W*. In such a stack, a box over a column of one childless box counts its subtree one narrower when it is centred, so its odd half goes right, under a border without a gap and inner line; a text list of one box doesn't.
- **A narrow box over a column.** The frame keeps clear of a column's line (style 2): the subtree counts as reaching, on the left, at least to 2 left of the line for a column of one childless box and 1 left of it otherwise, and in style 6 a further (*W* − *o*)/2. That decides only when the box is so narrow that its line is near its left edge, so the frame is wider than the box and its column alone would make it. A box over a longer column is also centred as if its subtree reached 1 left of the line, or 2⌊*o*/2⌋ − 1 inside the box's rectangle where that is further right: under an outer width of 6 or 8 the box and its column then stand 1 or 2 further left in the frame than the line alone would put them. In styles 7 and 9 the frame's left line is at least *W* − ⌊*o*/2⌋ left of that point, wherever the boxes stand. A text list reaching past its box sizes the frame differently: see [a text list below](#a-text-list-below).
- **A box over a hung column (styles 12 and 22).** Where the column's line reaches furthest, it counts ⌊*o*/2⌋ − 1 nearer the box: one unit further out with no border, where it is with the default border, and 1 nearer with an outer width of 4. The frame and the box's place both count it so, and the parent stands over the middle, rounded down. In style 22, a stacked box reaching past its column's boxes sizes its frame ⌊*W*/2⌋ narrower each side, so its outer line is (*W* − *o*)/2 outside the box, though the box is placed as before. So does a style 7 one. A [listed stack](#listed-stacks-styles-7-and-9) stands its boxes off its line by its frame's width before that narrowing, so its boxes, not its frame's right line, keep their place. Under a hairline, a box reaching furthest right itself over a style 16 column measures its frame at its reach too, as over style 12. Under a hairline, such a box measures its frame at its reach: in style 12, where the box reaches furthest right itself, at its reach rather than one short at its outline, so the frame's right line is on the box's; in style 22 a unit narrower on its right, so the frame's right line is on the column's line. Under a hairline stacked box the column's boxes still line up with its right edge, though its band is a unit short there.
- **A hairline frame round an even width.** When the stack's width is even, a hairline frame's outline starts a unit further right, past its left line, as a hairline box's does. A stack of boxes 89 wide under a parent as wide is then centred on the page as the parent alone would be.
- **A hairline frame below a box** is packed by its lines, as a hairline box is by its [reach](reach.md#what-it-counts-as-reaching): from its left line whatever its width, and in a row or beside a column's line a unit past its right line. A [listed stack](#listed-stacks-styles-7-and-9)'s hairline frame below a box reaches a unit past its right line wherever it is packed. So a frame round it stands *W* outside it on both sides; under a hairline text list's box, a stack of one 51 wide stands its frame's left line 22 from the list's line, as a box below stands its rectangle; and the next frame in a row stands 23 from it, whatever is inside either.
- **A staggered row below.** When a stacked box's subtree holds a staggered row whose first box has groups below, the row's [outline point](rows.md#the-outline) counts in the stack's width: where it is further left than anything drawn, the subtree reaches to ⌊*o*/2⌋ inside it, so the frame's left line is *W* − ⌊*o*/2⌋ outside the point. That is a unit with the default border, 48 left of a 91-wide first box, 2 with a single border of 4, 4 with one of 8, and none under a hairline.
- **Hairline stacks.** The right side of the stack's width is measured at the outline, one short of the reach, where the subtree that sets it ends in boxes; a text list's boxes count as such. Two things are measured where they are instead:
  - a stack's frame below, at its line, unless the stacked box is over text lists;
  - the stacked box itself, at its reach. The box sets the right itself when its subtree's right is short of the box's own reach, as when it is narrowed over groups within it ([a box wider than its groups below](#exceptions)), or level with it while its groups reach further left than the box. 🟡 That holds in every stack style and whatever the boxes are over; it is measured for style 6 stacks that aren't all over columns.

  So hairline stacks nested three deep, each of one box as wide, have their frames' lines a unit apart on both sides, and a hairline stacked box over pairs of one, which hang left of it, has its frame's right line on its own right edge and the pairs' box a unit inside the frame's left line. A subtree ending in boxes is centred by its outline too, so its odd half goes right, unless its box has groups below that lie within its width: that box sets the right itself, at its reach. The parent goes over the middle of the reaches, rounded as if they were one wider; but where the right is measured at the outline, over the middle of the reaches as they are. Either way that is the middle of the frame, rounded down, when the frame's width is even.

### A text list below

A text list's boxes are placed as if they had the default border ([place](#place)), but in a stack they count their own border at their right and bottom: ⌊*o*/2⌋ − 1 nearer than the default border's, with *o* their own border's outer width. That is a unit further with no border, where they are with the default border or a hairline, and 2 nearer with an outer width of 6.

- **Down the stack.** The next stacked box, and the frame's bottom line, are spaced from that bottom, when nothing hangs below the list's last box. When something does, they are spaced from that as from any subtree: a frame's bottom line is *W* below a box there. So a box after a text list stands 22 below the list's last text under any border, with the default spacing.
- **Across.** Where a text list reaches furthest right, the frame's right line is *W* outside that right, so *W* − ⌊*o*/2⌋ + 1 outside the list's boxes' rectangles. Under a hairline that right is [measured at the outline](#exceptions), as any subtree's that ends in boxes, so the parent stands over the frame's middle with no extra unit.
- **When every box has a text list below**, as an exception to [every box over a column](#exceptions), a box whose list reaches past it has a frame of its own. With *d* = (*W* − *o*)/2 (0 for a hairline) and *r* = *W* − ⌊*o*/2⌋:
  - it starts as a column's would: *d* outside the box's rectangle on the left and *d* outside the list's boxes on the right, or outside what hangs below them where that reaches further right, counted at its [outline](page.md#centred), ⌊*o*/2⌋ − 1 beyond its reach. So over a list of two whose first box has a box below reaching past it, the frame's right line is 0, 1, 2, 3 and 5 outside that box's rectangle under outer widths 1, 2, 4, 6 and 8;
  - it is widened, if need be, to the list's width measured from its line, ⌊width/8⌋ into the box, plus 2(*r* + 1), the larger half of the widening on the left. The list is measured there as if its boxes stood no further from the line than a single box: half the line's pen nearer when it has more than one box and its boxes aren't [nearer](columns.md#when-the-boxes-are-nearer) their line already. So a list whose first box has a narrower row of one below is measured as one whose first box has a column below; Where only text lists hang below the list's boxes and they reach past them, the width is 2 less, the lists below counted at their outline;
  - a hairline frame stands a unit left;
  - each box is centred in its frame, and the stack's frame is as wide as the widest.

  So a narrow box has the wider frame: under a border of outer width 6, a box 51 wide over a list of one has its frame's lines 1 outside it and 2 outside the list, and a box 117 wide or more has them at both.

  A box wider than its list counts as [a box wider than its groups below](#exceptions).
- **Styles 7 and 9**, when every box has a text list reaching past it: the frame's right line is *W* outside the lists, so *r* + 1 outside their boxes, a hairline's a unit less. In style 7 the frame is as wide as the style 6 frame above, so its left line is that far left of its right one. In style 9 the boxes stand the gap less half the pen from the line, as a column's, and the frame's left line stays the near gap from the line, less one more than the style 6 frame was widened, if it was. A style 9 box over a text list that stays within it keeps its frame's left line that far in too, where that is further left than the box alone would put it: under border `0x33`, ⌊*width*/8⌋ − 13 from the box's rectangle, up to 2 inside it. A box whose list runs beside the line (any but the last) moves the boxes further from the line by one more than its own style 6 frame was widened, so that the frame stays the near gap clear: by as much as it was widened under a hairline, whose frame stands a unit left. A list of more than one box with text lists below its boxes reaching past them counts the 2 its frame's width leaves out, so moves them 2 further. It does so too among boxes without lists.

### Drawing

- The frame is drawn as a box's border would be, along its four lines, with the **first box's border**: its width, colour and dashes. A double border draws both lines, the inner one ⌊*o*/2⌋ + gap + ⌊inner/2⌋ inside the outer. With no border there is no frame.
- The parent's line is a single line from its outline bottom to the frame's top line, at the parent's centre, with the group's pen and clip. A stacked parent's outline bottom is as [above](#down-the-page).

## Enclosed stack (style 19)

The Org Plus style 19 is a stack inside its parent's box. The parent's border goes round the parent's own text and the whole stack below it, and a hairline under the parent's text divides the two. There is no line from the parent and no frame of its own.

With *o* the group's first box's border's outer width, *W* its whole width, and the parent's own rectangle the one it would have without the group.

### The boxes

- The group's boxes are stacked boxes, as in a [stack](#the-boxes): fills without borders, sharing widths but not heights.
- A box that encloses a style 19 group itself is drawn with its border, shadow and text insets as any other box, and spaced by its reach, not shrunk.
- The boxes of a stack, enclosed or not, share the widest box's width, including a width that enclosing its own group gave it.

### Down the page

| | Position |
|---|---|
| the hairline | the parent's own rectangle's bottom; in a row, ⌈*o*/2⌉ below the lowest outline of the row's other boxes, with *o* that box's outer width, or the lowest own rectangle's bottom of another box in the row that encloses a group, if either is lower. So boxes enclosing groups in one row share the lowest hairline, and beside other boxes it is one below their outlines with the default border or a hairline, level with them with no border, and 4 below with an outer width of 8. A staggered row counts its upper and lower boxes alike; pairs, the boxes left of it |
| the first box's rectangle | 2 below the hairline |
| each further box | as in a [stack](#down-the-page) |
| the parent's rectangle's bottom | the lowest reach of the last subtree + *o*′, or + ⌊*o*/2⌋ when that subtree ends in boxes and the border is a hairline |

A box that encloses a group stands 2 lower than a stacked box would: its reach, *o*′, is above its rectangle instead of ⌊*o*/2⌋ inside it.

The parent's groups other than the enclosed one hang from its whole rectangle's bottom.

### Across

- The stack is sized as a [stack](#across), with the same exceptions. 🟡 A text list below one of its boxes counts its own border at its right and bottom, as [in a stack](#a-text-list-below). Where its frame would be is the parent's outline, if that is wider than the parent's own; the parent's rectangle is that, less its border's extent on each side.
- Otherwise the parent keeps its own width, and the stack is centred under it.
- A top-level box that encloses a group, an odd width across, in a column stands a unit further from its line.

### Lines

- A column's or pairs' line meets the parent at the middle of its own part: its outline top to its fill's bottom.
- In pairs, a box beside one that encloses a group is met at that box's middle.

### Drawing

- The parent's border goes round its whole rectangle.
- Its fill covers only its own part: down to *o*′ above its own rectangle's bottom.
- The hairline is drawn with a pen of 1 in the border's colour, across the innermost line of the border: from the outline's left to its right, or a double border's inner line's. For a hairline border it is a unit to the right. Where the parent's own width wins and every box has a column below, it stops ⌊*o*/2⌋ short at each end.
- At the top level, the root's group of style 19 is a stack, laid out and drawn exactly as style 6: its frame goes round the root, *W* outside it.

## Listed stacks (styles 7 and 9)

The Org Plus styles 7 and 9 are stacks hung beside a column's line instead of under the parent's centre: style 9's frame stands right of the line, as [style 2](columns.md)'s boxes do, and style 7's left of it, as [style 16](columns.md#style-16)'s do. The boxes inside are stacked boxes, spaced down the page as in a [stack](#down-the-page).

With *o* the first box's border's outer width, *W* its whole width, *g* `0x0054`'s horizontal gap and *near* = *g* + ⌊*o*/2⌋ for style 9 or *g* + *o* − ⌊*o*/2⌋ for style 7.

### The line

- The line stands where style 2's (for 9) or style 16's (for 7) would. Under a stacked box it is at the box's rectangle's left + ⌊width/8⌋ in both.
- It runs from where the parent's column line would start down to the **joining y**: ⌊(the first box's rectangle's top + the last box's rectangle's bottom − *W*)/2⌋.
- A horizontal runs from the line at that y to *near* beyond it, towards the frame.
- At the top level there is no line. The stack stands as if its line were at the root's stem, and that point counts in the chart's outline.

### Across

The stack's width is found as a [stack](#across)'s, but the boxes' rectangles stay lined up on the left instead of being centred: each box's rectangle starts the furthest any subtree reaches left of its box's rectangle inside the frame's left line. Where a box reaches beyond its rectangle further than a stacked box, as one that [encloses a group](#enclosed-stack-style-19) does, the boxes line up by their reach on the side away from the line instead: in style 9 by their left reach, and in style 7 by their left reach too, mirrored, so a hairline box's right side, a unit short, counts in full. Nothing is centred under the parent: the stack stands by its line, so a stack's rules for the parent's middle don't apply.

The boxes stand off the line by the frame's width as first found. Where the frame is then narrowed without its boxes, as a style 7 frame is [beside a style 22 column](#exceptions) or, under a parent, when every box is [wider than its groups below](#exceptions), the boxes keep their place and the frame's far line moves; nothing narrows a style 9 frame so.

- **Style 7**: the frame's right line, *W* outside the widest reach, is *near* left of the line. When every box has a column below, the frame's left line is at the boxes' reach, ⌊*o*/2⌋ inside their rectangles, so the boxes cross it: 2 inside under borders of outer width 4, 1 with the default border and none with a hairline.
- **Style 9**: the boxes go where a frame round the boxes alone would stand *near* right of the line, and further by as far as any subtree reaches towards the line between the parent's line's top and the last box's rectangle's bottom (the clearance that keeps a column's boxes off a line). A subtree reaching further left than its box widens the frame on the left, and the frame may then cross the line.
- **Style 9, nearer.** When every box but the last has a column, text list or style 9 group below, or something below it that stays right of its left edge, as a [column's boxes are nearer](columns.md#when-the-boxes-are-nearer), and so always for a single box, the boxes' rectangles stand *g* − ⌊pen/2⌋ right of the line, as a column's box does. The frame moves with them, unless the last box has groups below: then the frame's left line stays where it was, *near* right of the line, and moves only if a subtree reaches further left than its box.
- **Style 9, a column beside the line.** A box over a column (style 2), other than the last, keeps that column's line, ⌊width/8⌋ into it, *g* + 1 + *W* from the stack's line: a narrow box moves the boxes further out. Under border 22 (*W* = 8) a box 51 wide stands its rectangle 25 from the line, 65 wide 23, and from 81 wide the usual 21. The last box's column moves nothing, so a single box over a column doesn't either.
- In style 9 the frame's right line is *W* outside the widest reach, even where its left is *W* − ⌊*o*/2⌋.
- Over text lists reaching past their boxes the frame is sized as described under [a text list below](#a-text-list-below).
- **A hairline's width.** A subtree that ends in boxes is measured one short at its right, as in a [hairline stack](#exceptions), only where it reaches past its box; a box reaching furthest itself is measured at its reach.

For packing, the frame counts as a box's outline does: ⌊*o*/2⌋ − 1 outside its lines; a hairline frame's outline reaches its right line, a unit further right, whatever reaches furthest there. A style 9 frame keeps *near* clear on its left in the chart's outline, counted from where its left line would be with the default pen (a wider pen brings the line in, ⌊pen/2⌋ − 1 further, but not the outline), which matters once it reaches across its line: the chart is centred on the page by it.

### Drawing

The frame is drawn as a stack's, with the first box's border. The line and the horizontal are drawn with the group's pen.

## Stacked spacing

`0x0054` offset 16 is the gap between boxes that a style stacks in a column. For internal styles 4, 9, 13, 14, 18, 19, 28 and 33 the program keeps a separate value for it, which offset 16 is written from and read into.

## Evidence

- **A text list under an ordinary box:** a text list of three under a box, the second over a row of one, under borders 0, 0x0A, 1, 0x0C and 0x16 (`s5b0_` and `s18b0_` cases, 8 charts): the first text stands 30, 31, 32, 34 and 38 right of the line and the third text 39, 40, 40, 41 and 41 below the row's box. A single text-list box over a style 12, 16, 22 or 2 column under borders 0 and 0x16 (`sh_*_5` cases, 24 charts). The samples are `Generated/Style/TextListUnderBoxNoBorder`, `TextListUnderBoxThickBorder` and `TextListOverHungColumn`.

- **A text list's border.** Text lists of three and four boxes, every group style 5, under borders 0, `0x0A`, `0x0C` and `0x16`: the text stands where it does with the default border (`Box 2` at 505,220 under each), while the line down from the root text starts at 151, 150, 149 and 149 and the branches end at 497, 497, 499 and 499. The sample is `Generated/Style/TextListNoBorder`. With rows of bordered boxes under the text-list boxes, 4 of 8 such charts are one unit off.
- **Style 18.** Every group style 18 on the six trees of the Org Plus sweep, chains of three groups of styles 0, 2, 5, 16 and 18 with 18 among them, and style 18 under four borders: 75 charts. All match but six, the two cases that style 5 shares: a top-level text list over columns (two), and rows of bordered boxes under text-list boxes with a border other than the default (four). The sample is `Generated/Style/OrgPlus18`.
- **Text lists** were measured from the window origin and clip rectangle the program sets for each line of text. Text lists of one to three boxes with rows and columns below different boxes (`tlc_` cases), and `StyledTrees/Styled06` and `Styled36`. A box above a row in a column of several stands 25 from its line instead of 23.
- **A text list's boxes and the default border.** A text list of two under a box, with nothing below or a row of one below its last box, under borders 0, `0x0A`, 1, `0x0C`, `0x0D`, `0x0E` and `0x16`: each text stands 30 right of the line, its box 23 (`test_a_text_list_stands_off_its_line_as_with_the_default_border`). With a group of one hanging left of its line below the first box, a style 16 column's box stands 22 + ⌊*o*/2⌋ from the list's line and a style 18 list's box 23 under every border (`test_a_text_list_box_counts_what_hangs_below_at_that_groups_own_border`). Text lists of one to three boxes under every top style, a box among three over a nested group, and styles 6, 7, 9 and 19 below text lists, under borders 0, 1, `0x0A`, `0x0C`, `0x16` and `0x1F` (`textlists_s`, `_t`, `_u` and `_v` probes in the corpus, 505 charts): all match.
- **Style 9 over a text list beside the line.** A style 9 stack of a box over a text list of one to three boxes, the first nested over a list of two or not, and a childless box, with narrow or wide names, under borders 1, `0x0A`, `0x0C`, `0x0D`, `0x0E`, `0x16`, `0x18` and `0x1F`, and the same in styles 6 and 7 (`listed9_w` probes, 384 charts): all match. A narrow box over a list of one stands 21, 22, 24 and 28 from the line under outer widths 1, 2, 4 and 8, one more than its frame's widening of 0, 0, 2 and 6, as much under the hairline (`test_a_style_9_box_over_a_text_list_beside_the_line_moves_the_boxes_one_past_its_frames_widening`).
- **A narrow box over a longer column.** A top-level stack of one box 34 wide over a column of one over a column of three: its rectangle starts 0, 1, 2 and 3 inside the frame's left line under outer widths 2, 4, 6 and 8 (`test_a_narrow_stacked_box_over_a_longer_column_is_centred_by_its_narrowed_reach`). Counting only the line put it 2 further right under 8.
- **Rules that turned out to be one.** The C# layout was run over 8,130 charts (the 7,542 the program printed for the corpus and the 588 samples) with each condition below removed in turn, and a hash of every box, line, frame and text compared: none changes any chart.
  - The right side: "a text list sets the right" as a case apart from "measured at the outline"; "a box over a hung or mirrored column" as a case apart from "the box sets the right itself"; and limiting "the box sets the right itself" to style 6 stacks not all over columns. No chart has a style 19 or listed stack that tells the last apart, so it is 🟡.
  - A hairline frame's right: an outline a unit further right where a column reaches furthest, and a unit past the line in a row only where a frame inside sets the right. A unit past the right line for every hairline frame below a box, in a row's packing, gives the same charts.
  - A frame round an even-width hairline frame measuring it "at its left line": it follows from the frame below being packed from its left line.
  - Style 7 alone standing its boxes off by the unnarrowed frame: the difference is always 0 in style 9.
  - A text list counting its own border only in styles 6, 7 and 9: no chart has a text list below an enclosed stack's box under a border that tells it apart, so in style 19 it is 🟡.
  - Under a hung column left of its line, "where the line reaches furthest": there it always does.
- **Stacks** (internal style 14) were measured on labelled trees with borders of 0, 1, 2, 4 and 8, spacing values changed one at a time, and every other style below a stacked box, then checked on the style 6 groups of the styled trees.
- **The frame's width.** In `StyledTrees/Styled09`, a stacked box whose pairs reach 466 left of it and another whose column reaches 302 right of it make a frame 772 wide, 25 outside the widest subtree on each side. The same rule gives the 3 and 13 outside of `Styled26`, `Styled33` and `Styled34`. In the column routine (`0x41D011`), each stacked box's record holds its subtree's right and left reach from its rectangle's left (`+0x14`, `+0x18`), plus *o*. The frame's band is the largest of each (`0x420715`), and is drawn at `0x436BF7`. The frame's rectangle was traced to `0x436D89` with `emu.watch_writes`.
- **Every box over a column:** stacks of one, two and three boxes with 1 and 2 point borders. A stacked box over a column of two under each border 0, 1, 2, 4, 6, 8, 4-2-2, 6-2-2, 2-2-4 and 2-2-8 with short and long names (`sb_2_` cases, 20 charts): the frame's outer line is (*W* − *o*)/2 outside the box and the parent at the frame's middle, as in `Generated/Style/OrgPlus6OverColumnDoubleBorder` and `OrgPlus6OverColumnThickInnerBorder`. With a hairline the frame matches once its outline reaches a unit further right past a column (`Generated/Style/OrgPlus6OverColumnHairline`).
- **A box over a hung column:** a stacked box over a style 12 or 22 column of two under each border 0, 1, 2, 4, 6, 8, 4-2-2, 6-2-2, 2-2-4 and 2-2-8, with a name narrower and wider than the column (`sb_12_` and `sb_22_` cases, 40 charts): all match. With a hairline and a box wider than its column, the style 12 frame is at 460..762 round the box's right line at 762 and the column's line at 462; the style 22 frame at 461..762 round the box at 462..740 and the column's line at 762 (`test_a_hairline_stacked_box_wider_than_its_hung_column_ends_its_frame_at_its_reach`; samples `Generated/Style/OrgPlus6WideOverHungColumn12Hairline` and `OrgPlus6WideOverHungColumn22Hairline`). The parent stands 46 + *W* right of a style 12 box's left side with a short name. The samples are `Generated/Style/OrgPlus6OverHungColumn` and `OrgPlus6WideOverHungColumn`.
- **A style 9 box over a column beside the line.** A stack of two whose first box, 51, 65, 97 or 129 wide, has a column of two below, under borders 13, 14, 22, 23 and 51: the boxes stand 23, 25, 25, 27 and 29 from the line at width 51, falling by 2 for each 16 wider, down to 21 (`test_a_style_9_box_over_a_column_keeps_its_columns_line_clear_of_the_line`; `yn9_m` and `yn9_d2` cases; sample `Generated/Style/OrgPlus9NarrowOverColumnBesideLine`). A single box over a column stands 21 from it (`yn9_s1`, `yn9_s2`).
- **A text list below a stacked box, across.** A box over a text list of one, under borders `0x0D`, `0x16` and `0x33`, with the box's name 35, 117, 221, 278, 420 and 441 wide and the list's 49, 276 and 451, in styles 6, 7 and 9 (`yv` cases, 162 charts): all match. A style 9 box over a list of one within it, under border `0x33`, 51 to 177 wide: its frame's left line is 7, 5, 3 and 1 outside the box's rectangle at widths 51, 65, 81 and 97, 1 inside at 113, and 2 inside from 129 (`test_a_style_9_frame_over_a_text_list_within_its_box_goes_as_far_in_as_the_list_lets_it`; sample `Generated/Style/OrgPlus9OverTextListWithinBox`). Under border `0x16` the frame's left line is 5 outside a box 35 wide, 4 outside one 51 wide and 2 outside one 117 wide or more; in style 7 it is 4 outside, 2 outside and 2 inside. Styles 7 and 9 over text lists of one and two, and two boxes over lists of two, under the ten borders (`yt7_`, `yt9_`, 80 charts), and over text lists among columns and childless boxes under borders 1, `0x0A` and `0x16` with short and long names (`yn` cases with lists): all match. `Generated/Style/OrgPlus6WideOverWideTextList`, `OrgPlus7OverTextListsThickBorder`, `OrgPlus9OverTextListsDoubleBorder`, `OrgPlus9OverTextListHairline` and `OrgPlus9OverTextListAndBox`.
- **A text list below a stacked box.** Stacks of one box over a text list of one or two, two boxes over lists of two, and a childless box over one with a list of two, under borders 0, 1, `0x0A`, `0x0C`, `0x0D`, `0x0E`, `0x16`, `0x17`, `0x1F` and `0x33` (`yt6_` cases, 40 charts), and stacks of one box over lists of one to three boxes with names shorter and longer than the box and a box much wider than its list, under borders 1, `0x0A`, `0x0C`, `0x0D`, `0x0E`, `0x16` and `0x33` (`yw6_` cases, 63 charts): all match. Under a border 6 wide (`0x0D`) a single box over a list of one has its frame's lines at 572 and 652 round a box at 573 whose list's text starts at 608, and over a list of two at 572 and 652 round the same box, the text at 609. With a childless box beside it the frame is at 569 and 654 round the box at 572. The next box after a list of two stands 22 below the list's last text under all ten borders. `Generated/Style/OrgPlus6OverTextListsThickBorder`, `OrgPlus6OverTextListDoubleBorder`, `OrgPlus6OverTextListHairline` and `OrgPlus6WideOverTextList`.
- **A box wider than its groups below.** Stacks of one box over a narrower stack, row (style 0), staggered row (style 1) and column, and of two boxes both or one over a narrower stack, under borders 1, 2, 4 and 22 (`ts_` cases, 48 charts): the frame lines are at the box's rectangle with the default border, 2 outside it with a double border, and 1 outside it (*W*) when another box has no groups below. With every box's drop shadow 1 to 8 left the frame narrows by the shadow's offset, ⌊*s*/2⌋ on its left: a frame 268 wide round a box 274 wide at 6 left (`tf_` cases, 102 charts). The samples are `Generated/Style/OrgPlus6OverNarrowStack` and `OrgPlus6ShadowedOverStack`.
- **A frame's shadow in its parent's stack.** Stacks over stacks, every group style 6, with drop shadows 3, 6 and 8 left and right and 4 and 5 down (`q6_`, `tg_`, `th_`, `tn_` and `tk_` cases, 154 charts): a parent over a stack whose frame lines are at 462 and 738 with a shadow 8 right stands centred on 461 to 747; a frame round a stack whose last box has a shadowed stack below ends 2 below that shadow, 353 for a shadow reaching 352. The program saves the anchor of a top-level stack at the middle of its frame and shadow, 612 on a page whose middle is 612. The sample is `Generated/Style/OrgPlus6ShadowedNested`.
- **A hairline frame round an even width:** a stack of one to three boxes under a box, every box hairline, with the stacked boxes as wide as the parent and narrower (`i6_b10_` cases, 6 charts), against stacks of even-width boxes under a box and at the top level (`z6_`, `z6t_` and `u19_` hairline cases, 14 charts, whose stacks are odd widths): only the stacks whose width is even are centred as if the frame started past its line. The sample is `Generated/Style/OrgPlus6HairlineEvenStack`, a frame and parent on 566..656.
- **A staggered row below:** a stacked box over a staggered row of three whose first box has one to three stacked boxes below, every other group a stack, with short and long names (`v1_s6_` cases, 6 charts): the frame's left line is at 473 with the row's first box drawn from 521, 91 wide. The sample is `Generated/Style/OrgPlus6OverStaggeredRow`. Under other borders: the same tree in four shapes, short and long names, top styles 6 and 19 and pens 1 and 4, under borders 0, 1, 0x0A, 0x0C, 0x0E, 0x16 and 0x33 (`ts_` cases, 224 charts). With a short name the first box is drawn from 549, 53 wide, under the default border and the frame's left line is at 520; from 547, 55 wide, under border 0x0C and at 514; from 543, 59 wide, under 0x0E and at 502. `Generated/Style/StackOverStaggeredRowBorder14`.
- **A subtree ending in a stack further down:** a hairline stack of one box over a row (style 0) or staggered row (style 1) of one to three boxes, the first with a stack below (`tu_` cases, 80 charts with borders 0x0A and 1): the frame's bottom line is a unit below that stack's box, 293 for a box ending at 292. `Generated/Style/HairlineStackOverRowOfStack`.
- **Hairline frames round hairline frames:** in the `ts_` cases with border 0x0A, the stack under the staggered row's first box (a long name) has its frame at 494 to 548 round a stack whose frame is at 495 to 547. `Generated/Style/HairlineNestedStacks`.
- **Stacks and text lists over pairs, lists and rows, under a hairline.** A stacked box over pairs (style 3), a text list, a row or a staggered row of one to three boxes, the first or each over a row or a stack, under borders `0x0A` and 1 (`tu_` cases, 80 charts); nested stacks three deep with rows, staggered rows and columns between, short and long names (`tx_` cases, 90 charts): all match. A stack under a pairs or text-list box counts as a box down the page (30 charts differ without it, among them `tu_10_a_3_6`, where the pairs' next row stands 15 below the stack's frame line as below a box). A hairline box over pairs of one hanging left of it has its frame's right line on its own right edge (`tu_10_f_3_0`, frame 560 to 662 round a box 611 to 662). Frames nested three deep stand a unit apart (`tx_10_j_0_n`, left lines 583, 584 and 585). A frame whose right is set by a frame inside it keeps the next frame in a row 23 away (`tx_10_c_0_n`, 563 and 586). The samples are `Generated/Style/HairlineStackOverPairsOfStack`, `HairlineStackOverPairsLeft`, `HairlineStacksNestedInRow` and `HairlineStacksThreeDeep`.
- **A text list's box with something below it.** A box or stacked box over a text list of one or two whose first box has a row or a stack below, narrow, as wide or wide, under borders 1, `0x0A`, `0x0C`, `0x0D`, `0x0E`, `0x16` and `0x18` (`tk_`, `tk2_`, `tj_`, `tj2_` cases, 168 charts), a long-named first box over a narrow one under ten borders (`tn_` cases, 40 charts), and a text list whose first box is over one box of eight text widths (`tc_` cases, 56 charts): all match. What hangs below stands 22 + ⌊*o*/2⌋ from the line (`tk_10_0_d`, `tk_1_0_d`, `tk_12_0_d`, `tk2_13_0_d`, `tk2_14_0_d`: 22 to 26). A narrow box below counts at its border's outer edge (`tk2_13_6_n` nearer, `tk2_14_6_n` and `tk2_22_6_n` not). The frame round the list counts what is below at its outline (`tk_10_6_d` to `tk2_14_6_d`: 0, 1, 2, 3 and 5 outside it), a stack below at its left line (`tj_10_0_d`, 22 from the line), and in the outline that centres the chart a frame counts ⌊*o*/2⌋ − 1 beyond its reach (`tj_14_0_d`, the root at 567, 2 left of where its reach would put it). A list of one over a row ends the frame *W* below the row's box (`tu_10_f_5_0`, 291 under a box ending at 290). The samples are `Generated/Style/TextListBoxOverRowBorder14`, `TextListBoxOverStackHairline`, `TextListBoxOverStackBorder14` and `OrgPlus6OverTextListOverRowBorder14`.
- **A wide stacked box, and one over a column through a row.** A stacked box with a long or longer name over a row of one, two or three boxes, a column, or a row of one over a column, under borders 0, 1, `0x0A`, `0x0C`, `0x0D`, `0x0E`, `0x16`, `0x17`, `0x18`, `0x1F` and `0x33` (`ty_`, `tz_`, `tw2_` and `tq_` cases, 416 charts): all match. Under a hairline the frame round such a box is a unit outside it on the left and a unit inside it on the right (`ty_10_a_0_w`, 547 and 675 round 548 to 676). Over a row of one over a column, the frame is ⌊*W*/2⌋ outside the column (`tz_*_e_2_w`: 0, 1, 2, 3, 4 and 4 for borders `0x0A`, 1, `0x0C`, `0x0D`, `0x0E` and `0x16`). The samples are `Generated/Style/HairlineStackOverNarrowRow` and `StackOverColumnThroughRowBorder14`.
- **The parent over a hairline frame whose right a subtree's outline sets.** A top-level hairline stack over a row of three, the first box over a stack in a stack and the second over a stack (`Generated/Style/HairlineStacksNestedInRow`): the program saves the anchor x 611, the middle of the frame's lines at 508 and 714; the reaches, 77 left and 128 right, would give 612 rounded as if one wider. `OrgPlus6WideOverHungColumn22Hairline`, whose box's reach sets the right over a hung column, puts its parent where both roundings agree.
- **Enclosed stacks** (style 19): every group style 19, and style 19 under other styles and other styles under it, on eight trees with borders 0, 1, 10, 12, 14 and 22 and pens 1, 4 and 8 (`u19_` and `w19_` cases, 157 charts), with columns of one, two and three boxes below the stacked boxes (`m2_` cases), and in random trees: all match. The hairline is a pen-1 line under the parent's text; the first box's fill starts 2 below it, whatever the border. With borders 1, 12 and 14 the parent's outline is 1, 2 and 4 outside the stacked boxes, its extent; with a double border 22 it is 6. In rows, the hairline under an enclosing box beside an ordinary one is at 283 where it would be 281. In rows of three, the first box enclosing a group (or the first two), one box with two lines, under borders 0, 1, 0x0A, 0x0C, 0x0D, 0x0E, 0x16, 0x17, 0x18, 0x1F and 0x33 and as a staggered row (`tv_` cases, 150 charts): beside boxes ending at 227, 241, 248 and 255 under borders 0, 0x0C, 0x0D and 0x0E the hairline is at 227, 243, 251 and 259; a second enclosing box a line shorter draws its hairline at 266 with the first's. `Generated/Style/EnclosedInRowBorder14`, `EnclosedInStaggeredRow` and `EnclosedBoxesShareHairline`.
- **Stack frames with double and hairline borders**: stacks under a root and at the top level, with three boxes and with boxes over stacks and over rows, under borders 10 and 22. A double frame's outer line is 8 outside the boxes and its inner 3, and the first box is 6 below the frame's top line.
- **A narrow box over a column:** one stacked box in style 6, 7 or 9 over a column of one box and of two, nine box widths from 51 to 278, two widths of column box, under borders 1, 12, 13, 14, 22, 23 and 51 (`yx`, `yy` and `yz` cases, 468 charts). Under a 6-wide border the style 6 frame round a 51-wide box over a column of one 57-wide box is 92 wide whatever the box's width up to 65, where the box alone would make it 90. Under a double border, the box over a column of one stands a unit further left than under a single one.
- **Columns of one box under a stack**: stacks of two and three boxes over columns of one to three boxes, with childless boxes among them (`m2_6_` cases): a box over a column of one stands a unit right of one over a longer column, only when every box has a column.
- **Listed stacks** (styles 7 and 9): every group style 7 or 9, and each under and over other styles, on trees of one to three boxes per stack with columns, rows, stacks and text lists below, under borders 0, `0x0A`, `0x0C` and `0x16`, pens 1, 4 and 8, and with wide boxes (`l7_`, `l9_`, `k7`, `k9`, `j7`, `j9`, `w7` and `w9` cases): all 220 charts match. With the default border, the line under a three-box stack runs to 246, ⌊(184 + 311 − 2)/2⌋, and the horizontal from 647 to the frame's right line at 624, 23 away; under border `0x16` the join is ⌊(202 + 329 − 8)/2⌋ = 261 and the frame's outer line 24 right of the line. The samples are `Generated/Style/OrgPlus7`, `OrgPlus9` and `OrgPlus9Columns`.
- **Listed stacks over columns and pairs:** one box over a column of one, two and three, two boxes over columns of two, two boxes and three over columns, and a box over a column beside a childless one, in styles 7 and 9 over columns (style 2) and pairs (style 3), under borders 0, 1, 10, 12 and 22 (`y7_` and `y9_` cases, 120 charts), and `w7_s3_2`: all match. Under a double border the style 7 frame's outer lines are at 408 and 758 round boxes from 406 and columns to 750 (`Generated/Style/OrgPlus7OverColumnsDoubleBorder`). Two style 9 boxes over columns stand 21 right of the line at 450, the frame 23 (`OrgPlus9OverColumns`). A style 9 box over pairs that reach across its line puts its parent at 496 under border 12 (`OrgPlus9OverPairsThickBorder`) and, with a hairline, at 431 (`OrgPlus9OverPairsHairline`); a hairline style 7 box over pairs, reaching furthest itself, ends on its frame's right line at 693 (`OrgPlus7OverPairsHairline`).
- **A column's line under a text-list box.** A top-level text list over a column of two of style 2 or 16, its text one of 20 words: the line stands ⌊*w*/8⌋ + 1 into the box for every one, *w* the text's width. Where *w* is a multiple of 8, as for "Manager" (112, the line 15 in, 8 right of the text), that is a unit further right than ⌈*w*/8⌉; the other 16 can't tell the two apart (`test_a_column_under_a_text_list_box_has_its_line_its_texts_width_over_8_plus_1_in`; sample `Generated/Style/TextListColumnLine`). It also settles a top-level text list (5 or 18) over style 2 and 16 columns in the `tl_` probes.
- **Top-level style 19 and style 7 beside a style 22 column.** A top-level group of style 6, 19 or 7 over a style 22 column of two: styles 6 and 19 draw the same boxes, lines and frame under borders 0, 1, 10, 14, 22 and 51 and the default, the frame from the root's outline to a unit past the column's line (`test_a_top_level_style_19_group_is_framed_as_a_stack_beside_a_style_22_column`; sample `Generated/Style/OrgPlus19TopOverStyle22`). Style 7's frame starts a unit inside the root's outline and ends 2 past the line: the frame narrowed, the boxes where an unnarrowed frame would put them (`test_a_style_7_frame_beside_a_style_22_column_is_narrowed_but_its_boxes_keep_their_place`; sample `Generated/Style/OrgPlus7TopOverStyle22`). With the column's boxes leaves, all match under the same borders and a pen of 4; with a row below the first, some don't (see [columns](columns.md#what-differs-from-style-2)).
- **Top-level style 19 is style 6.** 72 pairs of charts, a top-level group of style 6 or 19 over a column of two of style 2, 12, 16 or 22, of leaves, over a row of two, one box or both, under borders 0, 1, `0x0A`, `0x0E`, `0x16` and `0x33`, the default border and a pen of 4: the program prints each pair identically (`test_a_top_level_style_19_group_is_laid_out_as_a_style_6_stack`).
- **A style 9 stack's outline with a wider pen.** A top-level style 9 stack over a column of two leaves of style 2, 12, 16 or 22 with a pen of 4: the frame's left line is a unit further in than with the default pen; over style 2 or 22 the boxes stand where they do with the default pen, so the outline's near gap is counted from the default pen's frame; over 12 and 16 the column's own line, wider with the pen, sets the outline (`test_a_top_level_style_9_stack_is_centred_as_with_the_default_pen`; sample `Generated/Style/OrgPlus9TopPen4`).
- **A hairline frame over style 16.** A hairline style 6 or 19 stacked box over a style 16 column of leaves, or over a row of two: the frame's right line is on the box's right, not a unit inside it (`test_a_hairline_stack_frame_is_on_a_box_reaching_past_its_style_16_column`; sample `Generated/Style/HairlineStackOverStyle16`).
- **A hairline listed frame's outline.** 96 top-level style 9 stacks over a column of two of style 2, 12, 16 or 22, of leaves or over a row, one box or both, under a root "A" over "Manager", "Managers" or "Manag", under a hairline and border 1: where the outline came out an even width, the 16 charts over style 2, 12 and 16 stood a unit left of where an outline a unit inside the frame's right line puts them, and none of the odd ones did. Counting the outline to the frame's right line, as the program centres it, matches all 96, the 56 style 6, 7, 9 and 19 charts under six borders, and every style 7 and 9 sample (`test_a_hairline_listed_frames_outline_reaches_its_right_line`; sample `Generated/Style/OrgPlus9HairlineTop`). Before, it was counted there only where a subtree reaches past the box.
