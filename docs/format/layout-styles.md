# Layout styles

A layout style says how a group's boxes are arranged under their parent. The code appears in four places:

| Record | Offset | What it styles |
|---|---|---|
| [`0x0042` GroupLayout](records/0x0042-group-layout.md) | 12, 14 | a group, and its assistant part |
| [`0x0FFD` GlobalInfo](records/0x0ffd-global-info.md) | 14, 18 | the defaults for new groups and new assistant groups |
| [`0x0052` StartGroupStyle](records/0x0052-start-group-style.md) | 0 | the starting group (ignored on read) |

This page says what each code is. The measurements for laying each out are in [rendering](../rendering/README.md).

## The styles of Microsoft's edition

Microsoft's edition offers eight. These are the only codes a file from it contains.

| File code | Name here | Arrangement |
|---|---|---|
| 0 | [row](../rendering/rows.md) | the boxes side by side under a horizontal joining line |
| 2 | [column](../rendering/columns.md#column-style-2) | one box per row, to the right of a vertical line. A short horizontal line joins the middle of each box's left edge to it. |
| 3 | [pairs](../rendering/columns.md#pairs-style-3) | two boxes per row, one on each side of a central vertical line |
| 4 | [fours](../rendering/columns.md#fours-style-4) | four boxes per row round two vertical lines: box, line, two boxes, line, box. A group of one box is laid out as pairs. |
| 5 | [text list](../rendering/lists-and-stacks.md#text-list-style-5) | as a column, but the boxes are drawn as text without outlines, and each shows only the template lines between its [markers](records/0x0023-box-template.md#the-two-markers) |
| 6 | [stack](../rendering/lists-and-stacks.md#stack-style-6) | one box per row inside a shared frame, hung from the parent by a single line |
| 25 | [assistants](../rendering/assistants-and-co-managers.md#assistants) | two per row on either side of the line down from the manager |
| 34 | [co-managers](../rendering/assistants-and-co-managers.md#co-managers) | a row, with the groups below hung from a second line under it |

Codes 0 and 2–6 are the six group styles on the Styles menu.

## File codes and internal codes

The program has its own numbering in memory and converts when it reads and writes. The internal codes matter only when reading the program's code, but the addresses and notes in these pages sometimes use them.

| File | Internal | File | Internal | File | Internal |
|---|---|---|---|---|---|
| 0 | 0 | 8 | 8 | 23 | 23 |
| 1 | 2 | 9 | 4 | 24 | 24 |
| 2 | 6 | 12 | 12 | 25 | 25 |
| 3 | 5 | 15 | 15 | 26 | 26 |
| 4 | 3 | 16 | 16 | 28 | 33 |
| 5 | 13 | 18 | 18 | 29 | 29 |
| 6 | 14 | 19 | 19 | 32 | 32 |
| 7 | 9 | 22 | 22 | 33 | 28 |
| | | | | 34 | 34 |

- The file codes the program writes are 0–9, 12, 15, 16, 18, 19, 22–26, 28, 29 and 32–34. Every other internal code is written as 0.
- Every other file code is read as style 0. So 10, 11, 13, 14, 17, 20, 21, 27, 30 and 31 aren't styles.
- Internal codes 23–33 are assistant layouts. The program keeps the default for those separately ([`0x0FFD`](records/0x0ffd-global-info.md) offset 18).
- 34 is the co-manager layout.

## The Org Plus styles

The other codes belong to the full Org Plus. Microsoft's edition greys them out on its Styles menu, but **it can still lay them out**: a chart marked as its own keeps any file code.

Drawn by the 1995 build for a root with four children, the first two with two children of their own:

| File code | Arrangement |
|---|---|
| 1 | **staggered row**: the children alternate between two heights, first high then low, each on its own drop from the joining line, so a wide row takes about half the width ([staggered rows](../rendering/rows.md#staggered-rows)) |
| 7 | **a stack left of a line**: the children are stacked boxes inside one frame, as in style 6, standing left of a vertical line that comes down from the parent as style 16's does. A horizontal joins the line to the frame halfway down it. A child's own children hang below it inside the frame ([listed stacks](../rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9)). |
| 8 | **split rows**: rows of four, two boxes either side of a trunk down from the parent's centre (2 + 1 for three children, 2 + 2 for four, and a fifth starts a second row), so the gap the trunk runs through is wider by a second [`0x0054`](records/0x0054-box-layout.md) offset 14. See [trunks](../rendering/columns.md#trunks-styles-8-and-15). |
| 9 | as 7, mirrored: the frame stands right of a line placed as style 2's |
| 12 | a [column](../rendering/columns.md#the-org-plus-columns) to the **right** of a vertical line, like style 2, but the line hangs from the middle of the parent's bottom edge by a short horizontal line |
| 15 | **pairs on a trunk**: the parent's stem runs down through the group, and the children hang in pairs from horizontal lines across it, one pair below the next. Each child's own children come below it before the next pair. See [trunks](../rendering/columns.md#trunks-styles-8-and-15). |
| 16 | a [column](../rendering/columns.md#style-16) to the **left** of a vertical line that comes down from the parent's right side: style 2 mirrored |
| 18 | a text list without outlines, to the left of the line: style 5 mirrored ([style 18](../rendering/lists-and-stacks.md#style-18)) |
| 19 | **enclosed stack**: the children are stacked boxes inside the parent's own box, below a hairline under its text, with no lines and no frame of their own ([enclosed stack](../rendering/lists-and-stacks.md#enclosed-stack-style-19)) |
| 22 | a [column](../rendering/columns.md#styles-12-and-22) to the left of a vertical line hung from the middle of the parent's bottom edge: style 12 mirrored |

The assistant styles, drawn for four assistants:

| File code | Arrangement |
|---|---|
| 25 | in pairs, one on each side of the manager's stem (the default) |
| 23 | a column to the left of the stem |
| 29 | a column to the right of the stem |
| 24 | a chain to the left of the manager, at its level, each joined to the next by a short line |
| 32 | the same chain to the right of the manager |
| 26 | half the chain on each side of the manager |
| 28 | stacked directly under the manager (as style 6) |
| 33 | stacked under the manager inside its outline (as style 19) |

The C# layout is a port of the program's own row and column routines ([groups](../rendering/groups.md)), so it lays out every style the program does, the Org Plus styles included ([staggered rows](../rendering/rows.md#staggered-rows), [columns](../rendering/columns.md#the-org-plus-columns), [trunks](../rendering/columns.md#trunks-styles-8-and-15), [style 18](../rendering/lists-and-stacks.md#style-18), [listed stacks](../rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9), [enclosed stacks](../rendering/lists-and-stacks.md#enclosed-stack-style-19), [other assistant styles](../rendering/assistants-and-co-managers.md#other-assistant-styles)).

### An assistant style on an ordinary group

The 1995 build saves style 33 on an ordinary group as 0. Reading a file that has an assistant style on an ordinary group, it does this:

- 23, 25, 28 and 29: it refuses the file, "Unable to complete operation".
- 33: it lays the group out as an [enclosed stack](../rendering/lists-and-stacks.md#style-33).
- 24, 26 and 32: it lays the group out as a chain of assistants, taking the group's last box for the [silent position](structure.md#silent-positions) that an assistant group stores last. That box is drawn on the parent's own rectangle, over it, and the others chain beside it. In 26 it also draws a link from the parent's right, where no box stands, to a point it reads from the group's block past its boxes. With one box, or none left after the silent position, a chain reads its last box but one and the segment before its last from the block too, so its boxes can overlap ([reading past a group's entries](../rendering/groups.md#slips-the-program-makes)). It saves the group with every box an assistant and no silent position, keeping the style, so the chart it saves is laid out the same when opened again, but the anchor it saves is the one it found before: the same chart saved again can have another.
- 34 without the [co-manager flag](records/0x0041-group.md) (offset 16): the boxes stand as co-managers, but the second joining line is drawn just above them and the rises below them run to nothing.

The C# layout ports the routines that do this, and lays such a group out as the program does.

### Styles the program changes as it lays out

A group that hangs from a silent position, as the groups below an assistants' silent position, below co-managers (which hang from their group's silent position, not written in the file) and below an [Org Plus 4 silent position](../rendering/rows.md#silent-positions) do, or from no box at all, is laid out in another style than its own:

- an enclosed stack, 19 or 33, as the plain stack of the same kind, 6 or 28;
- a chain of assistants, 24, 26 or 32, as style 25.

The program stores the style it lays the group out in, so a chart it saves has that style; a chart written with the group's own style is laid out the same. A chain also changes side by where its manager stands, and is saved as 24 or 32 accordingly ([chains](../rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32)).

Samples: `Generated/Style/ChainBelowCoManager` (24 saved as 25), `EnclosedStackBelowAssistants` (19 saved as 6) and `ChainBesideColumn` (24 saved as 32).

## Versions

### What Microsoft's edition does to another edition's styles

When the program opens a chart whose [writer id](records/0x0002-0x0003-version.md) isn't 4, it replaces every style outside its own eight and reports "Change some of the chart styles":

| File code in the chart | Becomes |
|---|---|
| 1 | 0 |
| 8 | 4 |
| 15 | 3 |
| 12, 16, 22 | 2 |
| 18 | 5 |
| 7, 9, 19 | 6 |
| 23, 24, 26, 28, 29, 32, 33 | 25 |

A chart with writer id 4 is left alone, whatever codes it has.

### Where each is seen

| Code | Seen in |
|---|---|
| 0, 2, 3, 4, 5, 6 | `Samples/Groups1`–`Groups6`, and `Samples/Generated/Style` |
| 25 | every assistant group, and `0x0FFD` offset 18 in charts |
| 29 | `0x0FFD` offset 18 in `3DGOLD.OPS` |
| 34 | `CoManager` |
| the rest | only in charts built for the harness |

## Evidence

- The two conversion tables are at `0x46FEB2` (writing) and `0x496F65` (reading).
- The program has two layout routines, named by its exports: `CHBHorizHandler` lays a group out as a row (`0x421E72`) and `CHBColumnHandler` as columns (`0x41D011`). A table filled at start-up maps each internal style to one of them. The column routine places boxes in rows of one, two or four beside vertical lines; the boxes-per-row routine is at `0x4383F0`.
- Internal styles 1, 2, 24, 26 and 32 use the row routine. The row routine itself sets a group below to 24 or 32 depending on which side of its parent it falls.
- The other assistant styles are laid out as ordinary ones: internal 23 as 16, 28 as 19, 29 as 6 and 33 as 14.
- Menu commands that aren't on the menu still apply the Org Plus styles: command 302 sets file code 1, 304 sets 9, 308 sets 8 and 309 sets 7. The greyed items Styles > 1, 7, 10, 11, 17 and 20 crash with a null pointer when sent directly.
- **Assistant styles on ordinary groups.** Group 2 set to each of 23–34 under a box in a row of two, and group 1 or 2 set to 24, 26, 32, 33 or 34 in trees of two and three levels (`ao_` cases, 756 charts): 23, 25, 28 and 29 are refused; 33 matches the enclosed stack. In style 24 under a root with children B2 and B3, B2 stands at 547 and B3 on the root at 624, both at the root's height; with B2, B3 and B4, B2 and B3 chain left of B4 on the root; style 32 puts the last box on the root and the rest right of it. Style 26's extra link ran to x 763 in one chart and −64 990 in another. `test_an_ordinary_group_in_a_chain_style_draws_its_last_box_on_its_parent`.
- **Saving a chained style on an ordinary group.** A row of three boxes under a box, its group in style 24, 26 or 32: the program saves the group with an assistant count of 3 and each box's type 2 (`test_an_ordinary_group_in_a_chain_style_is_saved_as_assistants`). `Generated/Style/OrgPlus24OnBoxAlone` was saved with the anchor x 873; opened and saved again it has 612, as the C# layout finds, and `OrgPlus26OnOrdinaryGroup` 611 and then 612.
