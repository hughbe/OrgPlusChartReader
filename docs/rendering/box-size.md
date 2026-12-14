# Box size

A box is first sized on its own, from its text. Then boxes on the same level share sizes.

## A box on its own

### With text

| | |
|---|---|
| width | its widest line + the left and right insets |
| height | its [lines](text.md#a-line-of-text) + the top and bottom insets |

The insets are the [template's](../format/records/0x0023-box-template.md): 8 in charts. Like the lines, they come from the **master template** (id 0), whatever the box's own template says.

With the defaults, one to four lines of 14 point text give heights of 49, 82, 115 and 148.

**A minimum text width.** A box that shares its width or its height counts its text as at least 18 wide. So a plain box holding only "x" or "i" is 18 + 16 wide.

### With no text

A box whose fields are all empty uses its stored size ([`0x0054`](../format/records/0x0054-box-layout.md) offsets 6 and 8), at least 34 × 25.

### With a picture

A [picture in the box's text](../format/pictures.md#a-picture-in-a-box) is drawn at exactly the size in its `0x0080`, and the box grows to fit it.

### What doesn't change the size

A box's own shadow, whatever its type or offsets. A **text** shadow [does](text.md#text-shadows).

## Rounded and octagonal boxes

A shaped box ([`0x0053`](../format/records/0x0053-border.md) offset 4) keeps its text clear of its corners. Each of its four insets grows by

> *e* = ⌊*m* × *k* ÷ (1 − 2*k*)⌋

where *m* is the shorter side of the box's natural size (text and insets), and *k* is:

| Shape | *k* |
|---|---|
| rounded | 0.3 × 0.25 = 0.075 |
| octagon | 0.5 × 0.2 = 0.1 |

So the box is 2*e* wider and taller. A box with "Name" and "Title" grows by 4 each side when rounded and 6 when octagonal.

- **An empty shaped box** grows 2*e* wider but **loses** 2*e* of height, down to 25 + 2*e*. Here *m* comes from the stored size, after the 34 × 25 minimum.
- **Text lists and stacked boxes** don't grow.
- **The minimum text width** of 18 applies before the corners are worked out. An octagonal box holding only "x" is 34 + 2 × 4 wide, not 30 + 2 × 3.

### Wrapping in a shaped box

A shaped box with a [wrapping](text.md#wrapping) field is sized in two passes.

1. **First pass.** The box is sized with each wrapping field as its widest word, and *e* is worked out.
2. **Its text width is set.** A box that shares widths takes its level's width so far, less its insets, *e* included.
3. **Second pass.** The text is wrapped at that width. *e* is worked out again from the wrapped text's height (the box's height less its insets). If it is larger, the box gets taller, its insets grow by the difference, and the box widens by twice the growth. That is the width it gives its level.

So an octagonal box wrapped to four 33-high lines has *e* = ⌊132 × 0.125⌋ = 16, not the 10 its natural 82-high size gives, and is 182 tall. A rounded one has 11, not 7.

**Which width it wraps at** depends on whether the box set its level's width:

- a shaped box **narrower than its level** wraps at the level's width less its natural insets;
- one that **set its level's width** starts again from its own width before widening, and wraps at its own text width.

The text is drawn as it was last wrapped, placed within the grown insets. A line then wider than its space starts at the inset instead of being centred to the left of it.

Two worked examples:

- An octagonal root wrapping "The quick brown fox jumps over" above narrower children wraps at 85, one word to a line, grows from *e* = 10 to 28 and ends 36 wider (`Generated/Text/WrapOctagonRoot`).
- A rounded root under wider children wraps at 63, and then at 139 − 16 − 2 × 6 = 111. So a box 139 wide, grown from *e* = 6 to 8, fits "a b c d e" on one line (`WrapRoundedRoot`).

## Shared sizes

Boxes then share sizes.

### The sharing flags

Two flags on each box ([`0x0051`](../format/records/0x0051-box.md) offsets 10 and 12) choose what it joins:

| Flags | The box |
|---|---|
| shares width | takes its level's width and contributes its own |
| doesn't share width | keeps its natural width and no longer widens others |
| shares height | the same for height |
| shares neither | keeps to itself, and its stored size (`0x0054` offsets 6 and 8) becomes its **minimum**, even with text |

Files from Microsoft's edition always have both set.

### What is shared

- **Height.** A box gets the height of the tallest box at its level.
- **Width.** A box gets the width of the widest box at its level **or any level below it**. So a wide box at level 2 widens levels 0, 1 and 2, while a wide box at level 1 leaves level 2 alone.

An empty box contributes its stored size.

### A chart with levels below its top boxes

Every box gives its width and height to its level across the whole chart. Any top box made wider widens all the top boxes.

This is the usual case: a chart with any box below the top is sized this way.

### A chart of top-level boxes only

When the root group has several boxes and none has anything below it, sizes are carried from one box to the next in order, and **only forwards**. A box gets the sizes of the boxes before it, not after.

Of two such boxes, a narrow four-line box followed by a wide one-line box come out 38 × 150 and 363 × 150. The second takes the first's height, but the first doesn't take the second's width.

### Groups below co-managers

They are a level below the co-managers.

### Assistants

A silent position doesn't count as a level: the groups below it are at its level, the assistants' level. So the parent's other children share sizes with its assistants, and the assistants' own children are a level below them.

### Silent positions

In a group whose silent positions may stand anywhere ([`0x0041`](../format/records/0x0041-group.md) offset 14, OrgPlus 4's), no box counts as a level: the groups below all its boxes, its silent positions and the others alike, are at the group's own level. The groups below the silent position that ends a group of assistants are at its level too.

So a box beside a silent position, its children and the silent position's children all share one height.

### Stacked boxes

A [stacked](lists-and-stacks.md#stack-style-6) box shares widths with its level but not heights. A [text-list](lists-and-stacks.md#text-list-style-5) box shares neither.

A box that encloses a group ([styles 19 and 33](lists-and-stacks.md#enclosed-stack-style-19)) doesn't take its level's width: it keeps its own and is widened to its stack. It gives its own width to the levels above it, but not to its own.

Once the chart is laid out, an enclosing box that is itself a stack's box (its group is style 6, 7, 9, 19, 28 or 33) gives the width its stack widened it to as well: to every level above it but the top. The boxes at those levels that take their level's width are widened to it, and the chart is laid out again. The width it gives is the one it was first measured at, before the boxes it encloses shared their width: an enclosing box among them is then wider than the rest, and they line up on the left, so the first measure can be wider than the final one. Laid out again, the boxes below the levels that changed keep the widths their stacks gave them the first time, so a column below a box its stack widened stands from the wider box's left from the start. The top level gets it too when a box within its enclosure, at any depth, is such a box enclosing a group with a box that has groups below it, narrower than the enclosing box, and widened by its own enclosure (one already wider than the stack it encloses leaves the top level as it is): under no border, where *W* is 0, a box enclosing only such a box is as wide as it, and the top level keeps its width. So a stacked box over a stacked box that encloses a stack is as wide as the enclosing box, and the root above them isn't; a stacked box enclosing a stack whose box encloses another over a column makes the root as wide as itself. Nor does it share its level's height: it keeps its own and gives it to no other box. A text list's box that encloses a group is sized as an ordinary box, widened to its stack, but gives its width to no other box, as the list's other boxes don't.

## Evidence

- **Assistants' levels**: with four assistants, one of them wide, the parent's other children take the wide assistant's width; an assistant's own children, beside a wide subordinate's children, keep theirs (the `aw` and `as` cases in [assistants](assistants-and-co-managers.md#evidence)).
- **Widths enclosed stacks give the levels above**: a chain of one box per level under the root, groups below it styles 6, 19, 19 and a column (`th9_6_19_19`): the root is 67 wide outside, as the stacked box. With the first below the root style 0 or 2 instead of 6, or the third 6 or a column, the root stays 36; with 7 or 9 it widens. With styles 6, 6, 19 the upper stacked box takes the enclosing box's 61 and the root stays 36 (`th10_` cases, 22 charts; `Generated/Style/NestedEnclosuresWidenRoot`, `EnclosureWidensStackedBoxAbove`). A stacked box enclosing a 42-wide encloser and a 34-wide box over a box, under border 12 (`Generated/Style/EnclosureFirstMeasureWidensRoot`, `v6_c_b12`): at `0x4213C7` the first measure has *F* 54 and *k* 8, so the stacked box is 54 and the root takes that; measured again with both enclosed boxes 42, *F* 54 and *k* 4, the stacked box is 50 and the root keeps 54. With columns below the enclosed boxes (`th6_*_19_2_c` cases), the first measure is 73 with a 34-wide box over a column, which the program lays out again at 65 when the stack shares its width (*R* 71, then 75, from the rectangle's left, the column's line ⌊65/8⌋ inside it), and the root takes 73. Under border 0 the same chain of styles 6, 19 and 19, and of 7 or 9 for 6, leaves the root 34 wide, both enclosing boxes being 59 (`th32_6_19_e219_b0` and its `7_`, `9_` and `e319` cases); under borders 1, 2, 3, 12, 13, 14 and 22 the root takes the outer box's 67 to 101. In the program the width reaches the top level through `0x43F098` (the write at `0x43F420`), only after the stacked box that set level 1 is measured again narrower; the boxes it widens take it at `0x44050A` when the driver measures them again. An enclosing box in a group that isn't a stack passes 0 there (`0x43F318`, the switch at `0x43F114` over internal styles 4, 9, 14, 19, 28 and 33). A stacked box enclosing a style 19 box that encloses a box over a box, every box's text "x" with its frame left empty by a field above it (`zz_ner_*` cases, 18 charts, and `tm_Generated_Style_NestedEnclosuresWidenRoot_1_2`, `_2_3`; sample `Generated/Style/NestedEnclosuresKeepRoot`): the inner enclosure measures 178 for a 180-wide box, so `0x4407A1` writes no width for its level, levels 0 to 2 take the innermost box's 180 at `0x43F420`, the stacked box's 183 is written for level 1 alone, and the root stays 180. In `NestedEnclosuresWidenRoot` the inner box is widened from 34 to 61 (`0x4407A1` for level 2, then `0x44088E` for level 1), and only then does `0x43F420` give level 0 the stacked box's 65.
- **Enclosing boxes**: a box enclosing a style 19 or 33 group beside a wider box at its level stays its own width, 91 against 276; a wide enclosing box beside narrow ones leaves them narrow and widens the root above them (`ae` and `af` cases). Beside a box of two lines, an enclosing box of one keeps its fill 49 tall, and with two lines it leaves the boxes beside it 51 tall (`tv_` cases in [enclosed stacks](lists-and-stacks.md#evidence), `Generated/Style/EnclosedInRowBorder14`).

- The measure is at `0x440DAD`. It gives a sharing box's text at least 18 of width at `0x4428CF`, before working out the corners. `Generated/Text/NarrowText`, `Generated/Shape/OctagonNarrowText`.
- The corner allowance was read from `0x440CD6`, and the second pass from `0x442CA2`. Measured on 3 texts and 13 stored sizes, both shapes, and on every border style, shadow and the dotted border line (`Generated/Shape`).
- The second pass wraps through the program's own text control (message `0x472`, sent only when the width has changed).
- **How sharing works in the program.** The sizing driver is at `0x43F494`. It measures every box once, tree by tree in the order of the root group's boxes, each box taking the largest sizes found so far at its level (and, for widths, the levels below). These are kept in a table of the levels with a changed flag on each (`0x44050A`), which holds, for each level, the widest width and the box that gave it. Measured again, that box replaces the entry with its own new width, even a smaller one. Then the driver looks for changed levels **below the top**: the top boxes' own level never counts. If it finds one, it measures every box again, down to the deepest changed level, with the sizes the first pass ended with. A chart with any box below the top always changes a level, so it always gets the second pass; a chart of top-level boxes alone never does. That is why the two cases above differ.
- Shared sizes across the chart: in `Connectors/Co6.opx`, whose first top box has a subordinate and assistants, any of the three top boxes made wider widens all three, and giving the last one four lines makes all three that tall. With the subordinate removed, the same three boxes come out 100, 168 and 244 wide, and only the last is tall. Emptying the widest of them makes all three the stored width, 182.
- The sharing flags: measured on a root with a text box and an empty box below it. Clearing the width flag on the text box let its sibling shrink to its own width, and clearing both made the text box the stored 300 × 200.
- Wrapping in shaped boxes: traced on 60 wrapping charts, rounded, octagonal and plain, all of which the C# renderer matches.
- Silent positions: a tall box below a silent position, beside a box with two children, in rows and in columns, with the silent position first or last, beside a childless box, and with a cousin under another top box (5 charts built record by record): the box beside the silent position, its children and the silent position's children are all 150 high with the tall box, its parent and the top box 51.
