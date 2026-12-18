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

## How the program sizes boxes

The sizing driver measures a group's boxes and those of every group below that has boxes to measure, or every box when the chart is opened. It goes group by group, each group's boxes in order, and each box's subtree straight after the box.

**The table of levels.** Each level of the chart has a width and a height in a table, with the box that set each. A box that shares a size gives its own to its level and takes the level's back. When it grows the level, its width also goes to the levels above that are narrower. When the box that set a level's size shrinks, the level is marked to be worked out again, and so are the levels above that took its width.

**Measured again.** When the driver has measured the boxes, it looks at the levels below the group's own (all of them, from the top group). A level marked to be worked out again starts from the next level below it that takes part, and its boxes give it their sizes afresh. Then every level down to the deepest that changed has its sharing boxes measured again, in their new sizes. Once more, the levels that changed during that pass are measured again.

The top level's own slot counts no boxes, so it never triggers a pass. A chart of top-level boxes alone has a table that counts no levels at all, though it has room for one: its boxes share through that level as they are measured but are never measured again, so [each takes only the sizes before it](#a-chart-of-top-level-boxes-only).

**Measuring a box.** The measure takes the box's template, compiled into rows of fields, and its text:

1. Each field that hasn't been measured is measured by the program's text control, through its name format when it has one. A field whose text is missing is made from an empty text, shown as the document's field has it.
2. Each row is as tall as its tallest field. Each field in it is given the width of its widest field, a wrapping field its widest word. The text is the widest row, at least [18](#with-text), or the stored width less the insets when the box shows nothing or shares neither size.
3. A shaped box's [corners](#rounded-and-octagonal-boxes) are worked out from the smaller side. Then the box gives its width to its level and takes the level's back, then widens to a group it encloses.
4. Its height is its rows inside the frame, at least 9. When the box shows nothing or shares neither size, it is at least the stored height less the insets, each grown by the corners, and less the corners' growth again: that is why [an empty shaped box loses 2*e*](#rounded-and-octagonal-boxes). The box gives its height to its level and takes the level's back, the extra going under the frame's rows.
5. Each row's fields share the text's width equally, and each field's text is aligned in its share.
6. When a field wraps, the box is measured a second time: each wrapping field is wrapped in its share, the rows are as tall as the wrapped text, and a shaped box's corners [grow with it](#wrapping-in-a-shaped-box).

A stacked or listed box measures only the rows in its frame.

**A measure too large to keep.** Each measured text is stored in the box's [collection of texts](groups.md#reading-the-texts) in place of the text. The [text control](text-control.md#reading-it-back) makes no object over 32,767 bytes, and the collection takes none that would make it larger than 30,000 bytes. Either way the field keeps the text it had:

- a field measured for the first time keeps the text as it was read;
- a name keeps its text before the name format;
- a wrapping field keeps its first pass's measure, on one line, and the box is as tall as that line.

So a wrapping name of 7,600 one-letter words at 1 point wraps to 282 lines, and one of 8,000 or 10,000 stays one line tall (`Generated/Text/WrapRefused`, `WrapTooLong`). When the measure of the empty text a missing field is made from can't be stored, the box's measure stops there.

The measure ends with the result of the last text it stored. A refused store fails it, unless the box's fields were placed in a new array, whose allocation gives the result instead, as it does the first time a box is measured. The sizing leaves a box whose measure failed marked to be measured.

### Slips the program makes

- **The text control keeps the width a field was wrapped at.** The driver gives its text control a width of 32,000. Wrapping a field narrows it, and nothing widens it again, so every box measured after a wrapping one in the same sizing is measured at that width. A field that doesn't wrap is as wide either way, so no difference shows.
- **A stacked box's fields outside its frame.** The measure leaves their places as its stack held them, but they are never drawn.

## Evidence

- **Assistants' levels**: with four assistants, one of them wide, the parent's other children take the wide assistant's width; an assistant's own children, beside a wide subordinate's children, keep theirs (the `aw` and `as` cases in [assistants](assistants-and-co-managers.md#evidence)).
- **Widths enclosed stacks give the levels above**: a chain of one box per level under the root, groups below it styles 6, 19, 19 and a column (`th9_6_19_19`): the root is 67 wide outside, as the stacked box. With the first below the root style 0 or 2 instead of 6, or the third 6 or a column, the root stays 36; with 7 or 9 it widens. With styles 6, 6, 19 the upper stacked box takes the enclosing box's 61 and the root stays 36 (`th10_` cases, 22 charts; `Generated/Style/NestedEnclosuresWidenRoot`, `EnclosureWidensStackedBoxAbove`). A stacked box enclosing a 42-wide encloser and a 34-wide box over a box, under border 12 (`Generated/Style/EnclosureFirstMeasureWidensRoot`, `v6_c_b12`): at `0x4213C7` the first measure has *F* 54 and *k* 8, so the stacked box is 54 and the root takes that; measured again with both enclosed boxes 42, *F* 54 and *k* 4, the stacked box is 50 and the root keeps 54. With columns below the enclosed boxes (`th6_*_19_2_c` cases), the first measure is 73 with a 34-wide box over a column, which the program lays out again at 65 when the stack shares its width (*R* 71, then 75, from the rectangle's left, the column's line ⌊65/8⌋ inside it), and the root takes 73. Under border 0 the same chain of styles 6, 19 and 19, and of 7 or 9 for 6, leaves the root 34 wide, both enclosing boxes being 59 (`th32_6_19_e219_b0` and its `7_`, `9_` and `e319` cases); under borders 1, 2, 3, 12, 13, 14 and 22 the root takes the outer box's 67 to 101. In the program the width reaches the top level through `0x43F098` (the write at `0x43F420`), only after the stacked box that set level 1 is measured again narrower; the boxes it widens take it at `0x44050A` when the driver measures them again. An enclosing box in a group that isn't a stack passes 0 there (`0x43F318`, the switch at `0x43F114` over internal styles 4, 9, 14, 19, 28 and 33). A stacked box enclosing a style 19 box that encloses a box over a box, every box's text "x" with its frame left empty by a field above it (`zz_ner_*` cases, 18 charts, and `tm_Generated_Style_NestedEnclosuresWidenRoot_1_2`, `_2_3`; sample `Generated/Style/NestedEnclosuresKeepRoot`): the inner enclosure measures 178 for a 180-wide box, so `0x4407A1` writes no width for its level, levels 0 to 2 take the innermost box's 180 at `0x43F420`, the stacked box's 183 is written for level 1 alone, and the root stays 180. In `NestedEnclosuresWidenRoot` the inner box is widened from 34 to 61 (`0x4407A1` for level 2, then `0x44088E` for level 1), and only then does `0x43F420` give level 0 the stacked box's 65.
- **Enclosing boxes**: a box enclosing a style 19 or 33 group beside a wider box at its level stays its own width, 91 against 276; a wide enclosing box beside narrow ones leaves them narrow and widens the root above them (`ae` and `af` cases). Beside a box of two lines, an enclosing box of one keeps its fill 49 tall, and with two lines it leaves the boxes beside it 51 tall (`tv_` cases in [enclosed stacks](lists-and-stacks.md#evidence), `Generated/Style/EnclosedInRowBorder14`).

- The measure is at `0x440DAD`. It gives a sharing box's text at least 18 of width at `0x4428CF`, before working out the corners. `Generated/Text/NarrowText`, `Generated/Shape/OctagonNarrowText`.
- The corner allowance was read from `0x440CD6`, and the second pass from `0x442CA2`. Measured on 3 texts and 13 stored sizes, both shapes, and on every border style, shadow and the dotted border line (`Generated/Shape`).
- The second pass wraps through the program's own text control (message `0x472`, sent only when the width has changed).
- **A measure too large to keep.** The measure stores each text with `0x4D9D6A`: the measured text at `0x441A5B`, the named one at `0x441B1E`, the wrapped one at `0x441CAB`, and the empty text at `0x441798` and `0x441802`. A refused empty text leaves the measure with 1 (`0x441838`, `0x44187F`). The other three keep 1 in the local at `-0x5BC` and go on with what the slot holds, read with `0x4D96E6`. When the control gives no object, the measured and wrapped sites skip the store and read the slot (`0x441A83`, `0x441CD3`); the named site skips both, keeping the text before the format (`0x441B5C`). The wrapped site first sets the text's measured width to −1 (`0x441C39`). The result at `-0x5BC` is replaced by the resize of the box's field places through `0x47566D` when their size changes (`0x4435AF` growing, `0x44372B` shrinking). The walk at `0x440070` clears the entry's `+0x2C` bit 2 only for a result of 0. On 15 wrapping names of 100 to 14,000 one-letter words at 1 point (`WrapAlone` with the name replaced), the program's box is 55 tall from 8,000 words up and grows below that, and the C# layout matches every one (`test_a_wrapping_text_too_long_to_store_keeps_its_one_line_text`, `WrappingTextTooLongToStore_KeepsTheNameOnOneLine`).
- **How sharing works in the program.** The sizing driver is at `0x43F494`. It walks the groups with `0x440070`, which measures each box marked to be measured (entry `+0x2C` bit 2), or every box when forced, and recurses into the groups below a box marked as having boxes to measure (bit 8). The table of levels (document object 100, `0x68`) holds a count at `+0x10` and, from `+0x14`, `0x28` bytes a level: the width, then the height, each a count of boxes, the group and entry that set it, the size and flags (1 changed, 2 taken from below, 4 shrank, 8 changed in this pass). `0x44050A` shares a box's size through it; `0x43F098` works out a shrunk level again; `0x4374AB` asks whether any level is changed or shrunk. A chart with any box below the top always changes a level, so it always gets the second pass; a chart of top-level boxes alone has a table counting no levels (`test_top_level_boxes_share_through_a_level_the_sizing_doesnt_count`), so it never does. That is why the two cases above differ.
- **The port of it.** `GroupLayout.Size` is the driver, the walk, `0x43F098`, `0x44050A` and `0x4374AB`; `GroupLayout.MeasureBox` is the measure, with `0x440CD6`, `0x440B25` (the text format the fields share) and `0x4F2CED` (aligning a text's lines). `SizingTests` checks the driver against 702 calls of the program's, recorded by `python -m orgharness.sizing` (`Data/sizing.json.gz`) as the generated samples and 19,240 probe and corpus charts were opened, each box's measure taken from the recording: every call matches, and leaving out the working out again changes 467 of them, the second pass of changed levels 17, the deepest level walked one less 495. `MeasureTests` checks the measure against 5,720 calls of the program's recorded by `python -m orgharness.measures` (`Data/measures.json.gz`): those the generated samples make, and one more from the same 19,240 charts that takes a branch none of them took (446 branches in all). The text control's results and the labels' widths are taken from the recording. Every call matches, but for two values the program takes from its stack: the places of a stacked or listed box's fields outside its frame, and the frame's top of the text list boxes in `Generated/Style/MarkersSecondLineFirstTextList`, whose frame comes after their last line ([drawn from a top never set](drawing.md#lines-inside-boxes)). A least text width of 17 changes 1,082 of the calls, a least frame of 10 changes 31, taking the corners' growth off the stored height once changes 16, a rounded box's ratio times 0.31 changes 5, the first row's middle rounded down changes 4,811, and sharing a row's width without its gaps changes 228.
- **The text control's width**: in `Generated/Text/WrapOctagonRoot` the root's four fields are measured at 32,000 and its wrapping field wrapped at 85 (message `0x472` at `0x441C30`); the children's eight fields are then measured at 85 (`test_the_text_control_keeps_the_width_a_field_was_wrapped_at`).
- **A stacked box's fields outside its frame**: in style 19 groups whose template has fields outside the frame, the measure (`0x440DAD`) leaves their places (entry `+0x158`, `0x2C` bytes a field) as the stack held them, values such as 538,101,128 for a field's left.
- Shared sizes across the chart: in `Connectors/Co6.opx`, whose first top box has a subordinate and assistants, any of the three top boxes made wider widens all three, and giving the last one four lines makes all three that tall. With the subordinate removed, the same three boxes come out 100, 168 and 244 wide, and only the last is tall. Emptying the widest of them makes all three the stored width, 182.
- The sharing flags: measured on a root with a text box and an empty box below it. Clearing the width flag on the text box let its sibling shrink to its own width, and clearing both made the text box the stored 300 × 200.
- Wrapping in shaped boxes: traced on 60 wrapping charts, rounded, octagonal and plain, all of which the C# renderer matches.
- Silent positions: a tall box below a silent position, beside a box with two children, in rows and in columns, with the silent position first or last, beside a childless box, and with a cousin under another top box (5 charts built record by record): the box beside the silent position, its children and the silent position's children are all 150 high with the tall box, its parent and the top box 51.
