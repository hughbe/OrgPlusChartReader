# Assistants and co-managers

Two arrangements that sit between a parent and its other children: [layout styles](../format/layout-styles.md) 25 and 34.

## Assistants

Assistants are a group of their own below the parent: the assistants, then a **silent position**, a box that isn't drawn ([the chart model](../format/structure.md#silent-positions)). The parent's other children are a group below the silent position.

### The assistants

They are laid out as [pairs](columns.md#pairs-style-3) on a line down from the parent's centre: the first on its left, the near gap from it, the second on its right, and so on in rows.

### They hang closer

The gap above any group is its spacing's [`0x0054`](../format/records/0x0054-box-layout.md) offset 10, which its boxes' own records set, and the program writes 0 there for assistants.

So an assistant's top is 0 + *o*/2 + offset 12 + *o*/2 = **24** below its parent's outline, where a row's would be 46.

### The silent position and what hangs from it

- The silent position has no size. It stands on the line, from the last assistant's middle down to the lowest reach of the assistants' subtrees.
- The parent's other children hang from it as from any box. Their joining line is offset 10 + *o*/2 below that reach, centred on the line.
- Their stem, or a single child's single line, carries the line on from the last assistant's middle. The line of a column, text list or pairs below it carries it on too, drawn unclipped, as below a silent position in a row ([rows](rows.md#silent-positions)).

So the line runs on down to them, and the assistants' subtrees must clear it **all the way down**, not just to the last assistant's middle.

### Nesting

Assistants can have assistants, and a chart's top group can be assistants.

## Other assistant styles

The Org Plus assistant styles ([layout styles](../format/layout-styles.md#the-org-plus-styles)) arrange the assistants differently. In each, the parent's other groups still hang from the silent position.

- **The silent position's level.** The groups below a silent position are at its level, the assistants' level, for [shared sizes](box-size.md#assistants), not a level below. That holds for style 25 too.
- **A row under a silent position** is centred as one under a top-level box when the assistants' parent is one: across its whole subtrees.
- **The silent position itself** takes no room beside its line: only the line through it counts in packing.

### One-sided (styles 23 and 29)

Style 23 puts every assistant left of the line down from the parent's centre, and 29 every one right of it, one to a row, as one side of [pairs](columns.md#pairs-style-3) does. The rows are spaced as pairs' rows are.

- In 23, the empty right side counts, to what is beside the group, as far out as a box there would stand: the near gap right of the line, from the line's top to its bottom.
- In 29, the line counts on its left at *x* + 1 − ⌊*w*/2⌋, as a top-level column's does.

### Stacked (styles 28 and 33)

Style 28 is a [stack](lists-and-stacks.md#stack-style-6) of the assistants under the parent, hung from it by a single line, and 33 an [enclosed stack](lists-and-stacks.md#enclosed-stack-style-19) inside the parent's box. They hang as close as assistants do: the group's gap above is the first assistant's own, 0.

- Style 28's frame stands 2*W* outside the boxes, *W* further than a stack's. For packing it counts where a stack's frame would be, *W* outside them.
- The silent position is placed, with no height, ⌈*o*/2⌉ below the frame's bottom line (28) or the parent's outline (33). The groups below it hang from there: their line starts there, and their joining line is the group's offset 10 below it.

### Chains (styles 24, 26 and 32)

The assistants stand in a row **at the parent's height**, their tops level with its top, beside it: all left of it in 24, all right in 32, and in 26 the larger half left and the rest right. The order runs left to right. Each subtree is packed against what is placed so far, nearest the parent first, as a row's are, starting from the parent's own box and the groups hung from the silent position.

- **The side by the parent's line.** When the parent stands beside a line, the chain goes wholly to the side away from it, whichever of the three styles it has: right of a parent in a column, text list or style 12 column (styles 2, 5, 12), left of one in a style 16, 18 or 22 column, and by the parent's side in pairs, trunks of pairs and fours (styles 3, 15, 4: left of the line for the first box of each pair, right for the second) and in split rows (style 8: the two boxes left of the trunk, the two right). In rows and stacks the style decides.
- **Beside a flat parent.** The assistants stand the parent's border's whole width *W* below a stacked parent's top, and *W* + 1 below a text list's box's, *W* its own border's.
- **Links.** A horizontal joins each two neighbours, all at one height: the highest middle among the parent and its assistants, each counting the lines outside its frame; a text list's box counts one unit below its top and half its first line, or half its whole height when it shows no text. A link runs from one's outline to the next's. At the parent, it stops ⌊*o*/2⌋ short of the parent's outline on its left and starts ⌈*o*/2⌉ beyond it on its right; at a stacked parent, it meets its rectangle. Its clip is its own length, 100 above and below.
- **The silent position** is ⌈*o*/2⌉ below the lowest outline among the parent and its assistants, and the parent's other groups hang from it. Their line still starts ⌈*o*/2⌉ below the parent's outline, or at a stacked parent's rectangle's bottom. With no group below it, the silent position takes no room, so the next box of the parent's column stands as it would without the chain.
- **A column below** hangs its line from the parent itself, as from a box with no assistants, at the parent's centre, and it is clipped at the parent as a stem.
- **An assistant's own groups** hang from it as from any box, but their line starts ⌈*o*/2⌉ below its outline.

## Co-managers

Co-managers are a row, like style 0, hung from the parent's joining line.

### A lone co-manager

A co-manager group of one box is laid out as an ordinary box: what is below it hangs from it, with no second joining line, its line starting ⌈*o*/2⌉ below its outline, as from a hidden box.

### The second joining line

A second joining line, `0x0054` offset 12 + *o*/2 below the co-managers, links the middles of their bottom edges:

- a **rise** from each co-manager's outline bottom down to the line, clipped at the box as a stem is;
- the line itself, in pieces between the co-managers' centres, split at the parent's stem.

**Segment numbers.** The segments are numbered as a row's, then the rises, then the second line's pieces. For two co-managers that is 0–4 and 5–8.

### The groups below

The groups below the co-managers hang from the second line, **under the parent's stem**, whichever co-manager the file names as their parent. The file names the first.

- Their joining line is the group's offset 10 below the second line.
- A group of one hangs from it as from an outline 1 above it, so its top is 45 below the line.
- The stem, or a group of one's single line, starts on the second line.
- The group is centred on the stem **by its own row**, even under a top-level box. The parent and co-managers stay centred over the co-managers. So a group whose boxes have their own children can stand off to one side of its subtrees.
- They are a level below the co-managers for [shared sizes](box-size.md#shared-sizes).

## Evidence

- **A column below the silent position:** `Generated/Org/EmptyAssistant` (a text list of one, style 5, below three assistants) and `Generated/Org/PairsSplit` (pairs, style 3) print the line from the silent position down to the column's box without a clip, 612,853 to 612,941 in the first (`test_a_column_below_the_assistants_silent_position_is_drawn_unclipped`).
- Measured from `Samples/Generated/Structure`, and on trees built record by record. `orgharness.trees` writes assistants and co-managers as the program does, which was checked against the program-written samples (`Structure/CoManagers` for co-managers).
- A top group of assistants: `Samples/Generated/Style/Style28`.
- The co-manager segment numbers were measured by hiding each segment in turn.
- **Chains, settled with random trees mixing every style** (`gen_hidden.py`, 160 charts built record by record): a tall assistant beside a manager of one line (`h11_019`): the subordinate row at 249, below the assistant's bottom 203, where a manager's bottom 137 would put it at 183; the link at 111, the manager's middle, for styles 24, 26 and 32 alike, and at the assistant's when the manager is the taller. The side: 66 charts, a manager in each of styles 2, 3, 4, 8, 15 and 16 among two, four and five boxes, at every place, under each chain style, and one-box groups of styles 0, 2, 3, 5, 6, 7, 9, 12, 16, 18 and 22. Beside a stacked manager, under borders 0, 1, 10, 12, 14 and 22, the assistant's text stands 0, 2, 1, 4, 8 and 8 lower than at the manager's top; beside a text list's, 1, 3, 2, 5, 9 and 9. The link meets a stacked manager at its rectangle: 618, 620 and 624 under borders 1, 12 and 14, where its outline less ⌊*o*/2⌋ would be 617, 618 and 620. In the program `0x42301E` starts from style 24 and switches to 32 by the parent's group's style and the parent's place in it (a table at `0x4230D6`). A column below a chain: style 16 under a chain, its line at 705, 10 in from the manager's right 715, from 138, clipped at 138.
- **A lone co-manager**: a co-manager group of one box over a row, a column, assistants and nothing, under borders 0, 1, 10, 12, 14, 22 and 31: the line below starts 0, 1, 1, 2, 4, 2 and 1 below its outline (`co` cases).
- **Styles changed below a silent position**: assistants of a co-manager (one, two or three of them) in styles 24, 26 and 32 are drawn exactly as in style 25, and in style 33 as in 28; a style 19 group below an assistants' silent position, an Org Plus 4 silent position or a lone co-manager is drawn as a stack. `0x41D067` sets the switch (19 to 6, internal 28 to 33) when the group has no parent group or its parent box is flagged silent (`0x80`); `0x423193` sets 25.
- **The other assistant styles**: every style from 23 to 33 on trees of one to four assistants, with and without subordinates, with assistants that have their own children and assistants, under a box at the top and one level down between siblings, with a manager taller than its assistants and an assistant wider than the rest, under borders 0, `0x0A`, `0x0C` and `0x16` and pen 4 (`as`, `ab`, `aw`, `ae` and `af` cases, 172 charts): all match. Style 28's frame is 2, 1, 4 and 8 further out than a stack's under the default border and borders `0x0A`, `0x0C` and `0x16`, their whole widths. A chain's link at the parent stops 1, 0, 0 and 2 short of a left parent's outline under the default border and borders 0, `0x0A` and `0x0C`, and starts 1, 0, 1 and 2 beyond a right one's. The samples are `Generated/Style/Assistants23` to `Assistants33`.
