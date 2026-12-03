# Displaying a chart

How Microsoft Organization Chart 2.0 turns the records of an `.opx` file into a picture: where it puts each box, how big it makes it, and what it draws. [`Notes.md`](Notes.md) documents the file format itself. This document starts where it stops: the file doesn't store where anything goes, so a reader that wants to show a chart has to lay it out the way the program does.

The aim is a renderer whose output is identical, unit for unit, to the program's own. Every rule here was measured from what the 1995 `ORGCHART.EXE` prints, using the harness (§1). The confidence markers are the same as in `Notes.md`:

- ✅ **confirmed**: measured from the program's output or read from its code;
- 🟡 **probable**: fits the evidence, but not pinned down;
- ❓ **unknown**.

The C# implementation is in [`Explorer/OrgPlusChartReader/Rendering`](Explorer/OrgPlusChartReader/Rendering) (§11).

## Contents

1. [Method](#1-method)
2. [Units, fonts and text](#2-units-fonts-and-text)
3. [The page](#3-the-page)
4. [Box size](#4-box-size)
5. [Borders and shadows: what a box occupies](#5-borders-and-shadows-what-a-box-occupies)
6. [Rows (style 0)](#6-rows-style-0)
7. [Levels](#7-levels)
8. [Other layout styles](#8-other-layout-styles)
9. [Connecting lines and connectors](#9-connecting-lines-and-connectors)
10. [Drawing](#10-drawing)
11. [The C# renderer](#11-the-c-renderer)
12. [Open questions](#12-open-questions)

---

## 1. Method

✅ The harness (`Harness/`) runs `ORGCHART.EXE` in an emulator and has it **print the chart into a metafile**: the picture an OLE host gets (`orgharness.app.OrgChart.open(..., metafile=True)`, which calls the program's own routine at `0x4CF20C` with an area to draw: by default the first page, 0, 0, 1224, 1584). `orgharness.scene.Scene` reads the metafile back as plain shapes in page view units: rectangles, lines, polygons and text, each with its pen, brush and font.

✅ `orgharness.goldens` does this for every sample and writes the result to [`Explorer/OrgPlusChartReader.Tests/Data/layouts.json`](Explorer/OrgPlusChartReader.Tests/Data/layouts.json): for each chart, every box rectangle, line, polygon and string the program printed. It draws each chart with an area of 20 pages across and 10 down (`orgharness.app.WHOLE_CHART`), so the goldens hold the **whole chart**, every page of it. Rerun it after changing a sample (`--jobs` shares the samples among that many copies of the program: 8 take about 20 seconds):

```bash
cd Harness && .venv/bin/python -m orgharness.goldens ../Explorer/OrgPlusChartReader.Tests/Data/layouts.json --jobs 8
```

With `--trees N` it first builds N random trees (`orgharness.trees`), has the program open and save them, and keeps them in `Samples/Generated/Trees`, listed in the manifest with their shape and text, so wide and deep charts are covered too.

Positions are measured on the **drawn outlines**: the outside edges of what the border pen paints.

## 2. Units, fonts and text

✅ Everything is in **view units**, 1/144 inch (`Notes.md` §1.2). A point is two view units.

✅ **Fonts** are Windows GDI fonts asked for by `CreateFont` with the height −2 × the point size, so the em is twice the point size in view units. The program measures text with GDI, and the renderer has to reproduce GDI's numbers:

- the **ascent** is `usWinAscent × em / unitsPerEm` and the **descent** is `usWinDescent × em / unitsPerEm`, each rounded to the nearest integer (halves to even) on its own;
- the **cell height** (`tmHeight`) is ascent + descent: 31 for 14-point Arial, 16 at 6 points, 163 at 72;
- a **character's width** is its advance width × em / unitsPerEm, rounded; a string's width is the sum of its characters' widths. Characters are looked up by their Windows-1252 byte.

✅ **Faces.** A face name from the font table (`Notes.md` §4.4 `0x400B`) is matched against the Windows 95 core fonts. ✅ When it reads the file, the program puts a face that isn't installed (in `Plus/Level2`, a font whose stored name is garbage) in place of the **last family the system lists that isn't a symbol font**. With the harness's alphabetical list that is Verdana, and so the program asks GDI for Verdana; with the list reversed it is Arial, and without Verdana it is Trebuchet MS. Which face that is on a real machine depends on its fonts. Beyond that, GDI turns a proportional face it doesn't have into Arial, and a fixed-pitch one (Courier, Fixedsys, Terminal) into Courier New. Bold and italic pick the matching font file, falling back to the regular one. The harness, and the C# renderer on macOS, use the TrueType files in `/System/Library/Fonts/Supplemental`, which are the same Microsoft core fonts.

✅ **A line of text** in a box is as tall as the cell height of its tallest font, plus 2: 33 for 14-point Arial, so one to four lines give 33, 66, 99 and 132.

✅ **Name formats** (`Notes.md` §5.9) are applied to a Name field's text before it is measured: the program measures and draws the formatted name, not the stored one.

## 3. The page

✅ **The page comes from the printer, not from the file.** The orientation and paper size in `0x0022` (offsets 4 and 32) and the paper fields of the `0x0089` DEVMODE make no difference to the layout: every value of each gives the same picture. The harness's printer gives a Letter page in portrait, **1224 × 1584** view units, and the samples were laid out on that page. A renderer takes the page size as an input.

✅ **Margins** are `0x0022` offsets 12–27 (left, right, top, bottom). The printer edge allowance (offset 28) doesn't move the chart.

### 3.1 Across the page

✅ With **centre horizontally** set (`0x0022` offset 10, set in every sample), the chart is centred between the left and right margins. What is centred is the chart's whole **reach**: the outermost drawn outlines, plus the room shadows reserve (§5). The anchor x (offset 36) is ignored.

✅ **A chart wider than the page** is centred across as many pages as it needs. With *W* the page width, *L* and *R* the margins, *E* the chart's reach and *n* = ⌈*E* / (*W* − *L* − *R*)⌉ pages:

> chart's left = ⌊(*L* + *n* × *W* − *R* − *E*) / 2⌋

So it is centred between the left margin and *n* pages less the right margin. Examples:

- A chart 1381 wide on a 1224 page (two pages) has its left edge at 533.
- One 2788 wide (three pages) is at −782 + 1224.
- A row 1943 wide with margins of 200 and 100 is at 302 (`Samples/Generated/Layout/MarginsTwoPages`).
- One 1100 wide with margins of 72 takes two pages, though it would fit one page without its margins.

The rounding is downwards on the left edge: a single box 113 wide sits at 555, not 556.

✅ With centre horizontally **clear**, the top-level boxes' stem (§9: a single top box's centre, or where a parent of several would stand) is at the anchor x (offset 36), a position on the page: the margins aren't added. But the chart's reach is then kept one inside the first page's right margin, and after that one inside the left margin, which wins. The chart is printed on as many pages as its reach then needs, and the title is centred across them. Measured with a single top box and with `Connectors/Co6` (three top boxes over a subordinate with assistants), with margins of 0 to 400 and anchors of 200 to 900.

✅ **The program saves the anchor x it ended up with**: the stem's x on the page, centred or not. That holds for all 338 program-written charts the layout covers (`GeneratedSampleTests`). It is why a left or right shadow moves the anchor by 2 in the samples (`Notes.md` §5.3): the shadow's room changes the chart's reach, and so where the centred chart's stem falls.

### 3.2 Down the page

✅ **The anchor y** (`0x0022` offset 40) is a position on the page, measured from the top of the page. The top margin isn't added to it. But the chart never starts above the **title's block**:

> top = max(anchor y, top margin + 4 + the title's lines × (cell height + 2) + 4)

The title is part 1 of the chart title (`Notes.md` §4.4 `0x4009`), in its own font. Its lines are separated by carriage returns, and an empty title still takes one line. So a chart with a one-line 14-point title can't start above 41 below the top margin, and a second title line moves that down by 33. The samples' anchor of 41 is exactly that limit.

✅ The top-level boxes then start as if they hung from a joining line at that top (§7):

> drawn top of a top-level box = top + `0x0054` offset 10 + the root group's `0x0042` offset 6 + `0x0054` offset 12 + *o*/2 + its shadow's room above it

With the defaults (22, 0, 22, *o* = 2) a chart at the limit starts at 86.

✅ **Centre vertically** (`0x0022` offset 8; `Samples/Generated/Layout/CentreVertically`, `CentreVerticallyMargins`). The chart is placed midway between the bottom of the title's block and the page height less the bottom margin. It is placed as if it started *a* above its top boxes' outlines, with *a* = offset 10 + the root group's drop + offset 12 − 5 (39 with the defaults). So with *T* the title block's bottom, *B* the bottom margin, *H* the page height and *h* the chart's height from its top outlines to its lowest reach, the top boxes' outlines are at ⌈(*T* + *H* − *B* + *a* − *h*) / 2⌉. Measured with charts one to four levels deep, titles of one to three lines, top and bottom margins of 100, different gaps and a group drop. The anchor y is ignored.

### 3.3 What is printed

✅ The metafile holds what is in the area the host asks for. The program leaves out a box whose outline starts outside the area, and its text, and a group's lines when they start outside it. A larger area takes in more of the chart without moving it, so an area of many pages gives the whole chart (`orgharness.app.WHOLE_CHART`). An area whose corner isn't at 0, 0 moves the picture by that much.

So with the first page as the area, which lines beyond its right edge are printed depends on where each group's lines start. Measured on `StyledTrees/Styled06`, which is three pages wide: with the first page it prints 7 boxes, and with four pages all 27, at the same positions.

✅ The program refuses a chart larger than about 20 × 15 inches (`Notes.md` §6).

## 4. Box size

✅ **A box with text** is as wide as its widest line plus the left and right insets (`0x0023` offsets 2–9, in the order top, left, bottom, right; 8 in charts, 4 in the style file). The insets, like the lines, come from the master template (id 0), whatever the box's own template says: with the master's margins set to 4 and the box's template's left at 8, a two-line box is drawn with insets of 4 (`s_m4` in the harness experiments). A chart without a master uses the box's own. It is as tall as its lines (§2) plus the top and bottom insets. With the defaults, one to four lines of 14-point text give heights of 49, 82, 115 and 148.

✅ **The template decides the lines.** Each `06` opcode ends a line and each `01` places a field on it (`Notes.md` §4.4 `0x0023`). A field flagged `09` (hidden) isn't shown, and a row whose fields are all hidden takes no space. Without wrapping, an empty field takes no height.

✅ **Wrapping** (text-style property `0x06`, set on the field: each field's own style section overrides the canvas default, and the samples' fields have it off):

- a wrapping field adds only its **widest word** to the box's natural width, counted with the space after it, or one more for the field's last word: "wraps x" gives "wraps " (83), "x wraps" 75 + 1 (measured on 13 texts and 7 trees);
- its text is then word-wrapped to the box's final width, after the level's widths are shared;
- so a box alone at its level wraps one word per line, a box beside a 180-wide sibling wraps "The quick / brown fox / jumps", and a box beside a wide sibling fits it all on one line;
- the line breaks fit the words without a trailing space: "with a" (74) stays on one line in 79;
- an empty field still takes a line's height when wrapping. The lines come from the master template (id 0): a box's own template lists only its non-empty fields, so a box whose template leaves out an empty wrapping field still gets its line.

✅ **Style runs** (text-style records with a character position, `Notes.md` §4.6): a field is measured and drawn piece by piece, each piece from its run's start in its run's style (the style before it with the run's properties applied), the next piece starting where the last ends, on one baseline. `Connectors/Co6.opx` draws "Other Co" in the field's font and "-Worker" in font 1 right after it.

✅ **Field labels** (text-style property `0x05`): when set, the field definition's label and ": " are drawn at the left inset, the value is aligned in the rest of the line, and the box widens to the widest label plus value.

✅ **A picture in box text** is drawn at exactly the size in its `0x0080` (offset 2), and the box grows to fit it.

✅ **A box whose fields are all empty** uses the stored size instead (`0x0054` offsets 6 and 8), at least 34 × 25.

✅ **A rounded or octagonal box** (`0x0053` offset 4) keeps its text clear of its corners: each of its four insets grows by *e* = ⌊*m* × *k* ÷ (1 − 2*k*)⌋, where *m* is the shorter side of the box's natural size (text and insets) and *k* is 0.3 × 0.25 = 0.075 for a rounded box and 0.5 × 0.2 = 0.1 for an octagon (read from `0x440CD6`). So the box is 2*e* wider and taller, and its text 2*e* narrower than the box less its insets. A box with "Name" and "Title" grows by 4 each side when rounded and 6 when octagonal. An **empty** shaped box grows 2*e* wider but loses 2*e* of height, down to 25 + 2*e* (*m* from the stored size, after the 34 × 25 minimum). Text lists and stacked boxes don't grow. Measured on 3 texts and 13 stored sizes, both shapes, and on every border style, shadow and the dotted border line (`Generated/Shape`).

✅ **A shaped box with a wrapping field** grows again once it is wrapped (read from `0x442CA2`, the sizing routine's second pass over the box): *e* is worked out again from the wrapped text's height (the box's height less its insets), and if that is larger, the box gets taller and its insets grow by the difference. So an octagonal box wrapped to four 33-high lines has *e* = ⌊132 × 0.125⌋ = 16 rather than the 10 its natural 82-high size gives, and is 182 tall; a rounded one 11 rather than 7. ✅ **Where it wraps** (read from the measure, `0x440DAD`, and the level table, `0x44050A`). The measure runs twice over a box. The first pass sizes it with each wrapping field as its widest word and grows *e*; then a box that shares widths asks the level table for its level's width so far, and its text width becomes that less its insets, *e* included. The second pass wraps the text at that width, through the program's own text control (message `0x472`, sent only when the width has changed), grows *e* again from the wrapped height, and widens the box by twice the growth: that is the width it gives its level. The level table keeps, for each level, the widest width and the box that gave it; measured again, that box replaces it with its own new width, even a smaller one. When the chart has levels below its top boxes every box is measured a second time (§4.1), with the widths the first round left: so a shaped box narrower than its level wraps at the level's width less its natural insets, and one that set its level's width starts again from its own width before widening and wraps at its own text width. Its text is drawn as the measure last wrapped it, placed within the grown insets; a line then wider than its space starts at the inset rather than being centred to the left of it. So an octagonal root wrapping "The quick brown fox jumps over" above narrower children wraps at 85, one word to a line, grows from 10 to 28 and is 36 wider (`Generated/Text/WrapOctagonRoot`), and a rounded root under wider children wraps at 63 and then at 139 − 16 − 2 × 6 = 111, so a box 139 wide grown from *e* = 6 to 8 fits "a b c d e" on a line (`WrapRoundedRoot`). Traced on 60 wrapping charts, rounded, octagonal and plain, which the renderer now matches. ✅ The measure gives the text of a box that shares its width or height at least 18 of width (`0x4428CF`), before working out the corners; one that shares neither is held to its stored size instead (§4.1). So a plain box holding only "x" or "i" is 18 + 16 wide (`Generated/Text/NarrowText`), and an octagonal one 34 + 2 × 4, not 30 + 2 × 3 (`Generated/Shape/OctagonNarrowText`).

✅ **Box shadows don't change a box's size**, whatever their type or offsets (§5).

✅ **Text shadows do** (text-style properties `0x0C`–`0x0E`), measured with offsets (1, 1), (2, 2), (3, 1) and (−2, −2) on a two-line box:

- **Drop and block shadows** (codes 1 and 2) add the horizontal offset to the width if it is positive, and the vertical offset's size to each line's height.
- **The 3D types** (codes 7 and 8) add the horizontal offset's size to the width, and twice the vertical offset's size to each line's height.
- **The text** moves down by the vertical offset's size for the 3D kinds, and for drop and block shadows only when the offset is negative. It keeps its x: a centred line is centred in the wider box.
- ✅ **Drawing**, measured with offsets (2, 2), (3, 1), (−2, −2), (1, 3), (0, −4) and (2, −2) of every kind, before the text itself. With *n* the larger of |*h*| and |*v*|, and each step's offsets truncated:
  - **drop** (1): one copy at (*h*, *v*) in the shadow colour (property `0x0A`);
  - **block** (2): *n* copies, copy *k* at *k*/*n* of the offsets;
  - **3D** (7): *n* copies stepped towards the offsets in the shadow colour, then *n* stepped away in the second colour (`0x0B`); 8 the other way round.

### 4.1 Shared sizes

✅ Boxes then share sizes. The program sizes the **tree under each top-level box in turn**, in the order of the root group's boxes, and carries what it has found from one tree to the next:

- **Height.** A box gets the height of the tallest box at its level (its depth in the tree), counting this tree and the trees before it.
- **Width.** A box gets the width of the widest box at its level **or any level below it**, again counting this tree and the trees before it. So a wide box at level 2 widens levels 0, 1 and 2, while a wide box at level 1 leaves level 2 alone.
- **Order.** Within one tree, every box at a level shares, whatever the order of its siblings. But a top-level box only gets the sizes of the trees before it, not after. Of two co-workers at the top, a narrow four-line box followed by a wide one-line box come out 38 × 150 and 363 × 150: the second takes the first's height, but the first doesn't take the second's width.

✅ **The sizing flags** (`0x0051` offsets 10 and 12) choose, box by box, which shared sizes a box joins:

- offset 10 set: the box both takes and contributes to the shared width; clear: it keeps its own natural width and no longer widens others;
- offset 12 set: the same for the shared height;
- both clear: the box keeps to itself, and the stored size (`0x0054` offsets 6 and 8) becomes its **minimum**, text boxes included. In every other case the stored size only sizes empty boxes.

Measured on a root with a text box and an empty box below it: clearing offset 10 on the text box let its sibling shrink to its own width, and clearing both made the text box the stored 300 × 200. Files from this edition always have both set.

✅ **When the chart has levels below its top boxes**, sizes aren't carried tree by tree: every box gives its width and its height to its level across all the trees, an empty one its stored size. Read from the sizing driver (`0x43F494`): it measures every box once, in the order above, each box taking the largest sizes found so far at its level (and, for widths, the levels below), kept in a table of the levels with a changed flag on each (`0x44050A`). Then it looks for changed levels below the top: only those count, and the top-level boxes' own level never does. If it finds one, it measures every box again, down to the deepest changed level, with the sizes the first pass ended with. A chart with any box below the top always changes a level, so it always gets the second pass; a chart of top-level boxes alone never does. In `Connectors/Co6.opx`, whose first top box has a subordinate and assistants, any of the three top boxes made wider widens all three, and giving the last one four lines makes all three that tall; with the subordinate removed, the same three boxes come out 100, 168 and 244 wide, and only the last is tall. Emptying the widest of `Co6`'s top boxes makes all three the stored width wide (182), so empty boxes join in too.

## 5. Borders and shadows: what a box occupies

### 5.1 The drawn outline

✅ A border is an outer line of width *o*, then for a double border a gap and an inner line (`Notes.md` §5.1). It is drawn around the box's rectangle: on the left and top it reaches *o* − ⌊*o*/2⌋ (+ gap + inner) outside the rectangle, and on the right and bottom ⌊*o*/2⌋ (+ gap + inner). A box with no border (style 0) is painted to its rectangle.

✅ **But a box counts as reaching *o* − ⌊*o*/2⌋ on every side**: for packing, levels and centring on the page. Only an odd width tells the two apart, and only the hairline (1) is odd. So a hairline box reaches 1 below and right of its rectangle, though its outline is drawn at the rectangle's right and bottom. Boxes in a row are then 22 + 2⌊*o*/2⌋ apart, reach to reach: 23 between hairline outlines, 24 between 1 pt ones. Measured on hairline rows of one, three and a deeper tree, with and without raised-frame shadows. The same reach sets the rest:

- a box's middle, where a column's or pairs' line meets it from the side, is the middle of its reach, so a hairline box's is half a unit lower than its outline's;
- boxes one under another in a column are offset 16 + 2⌊*o*/2⌋ apart, reach to reach;
- a stack's frame starts offset 12 + ⌊*o*/2⌋ below its joining line (§8.6).

Measured on hairline columns of one and three boxes, pairs and stacks, alone and in a deeper tree, with and without raised-frame shadows. In a stack, the gap below a stacked box's subtree and the subtrees' right side are measured to outlines (§8.6).

✅ The box's rectangle is centred on the box's centre x with its left at centre − ⌊width / 2⌋.

### 5.2 The room a shadow reserves

✅ A box's shadow (`0x0092`) reserves room beside the box. With *h* and *v* its horizontal and vertical offsets:

| Shadow type | Room reserved |
|---|---|
| 0 none | none |
| 1 drop, 2 block, 9 outline | \|*h*\| on the side *h* points to, \|*v*\| on the side *v* points to |
| 3 tapered | \|*v*\| on the side *v* points to; nothing at the sides |
| 4 flared | \|*h*\| on **both** sides, \|*v*\| on the side *v* points to |
| 5 raised, 6 sunken, 7 raised frame, 8 sunken frame | \|*h*\| on both sides and \|*v*\| above and below |

Measured on a parent with three children, every box with the shadow, with offsets (4, 4), (−4, 4), (−4, −4), (8, 8), (2, 6) and (6, 2), and with the shadow on the parent only or the children only. ✅ The border's shadow-edges field (`0x0053` offset 6) makes no difference: the room comes from the `0x0092` alone.

✅ **A box's reach** is its drawn outline plus its shadow's room. The reach, not the outline, is what boxes are packed by (§6), what levels are spaced by (§7) and what is centred on the page (§3). So a drop shadow of (4, 4) on every box puts 28 between neighbouring outlines instead of 24, and moves each level down 4.

## 6. Rows (style 0)

✅ Measured with the default style (file code 0, boxes in rows) on the program-written samples and 26 random trees.

**Packing.**

- A group's boxes are placed left to right.
- Each box's whole subtree is packed against its left neighbours' subtrees **row by row**, not by bounding box: at every level, neighbouring reaches are `0x0054` offset 14 + *o* apart (24 with the defaults, where *o* is the outer width of the box being placed). So a childless box sits right beside a neighbour whose children spread out below it.
- ✅ `0x0051` offset 20 adds that much space before a box along its row: 50 makes the gap 74. It does nothing before a group's first box (`Samples/Generated/Layout/SpaceBefore`). Offset 24 does nothing.

**The parent's position.**

- ✅ **A top-level box** is centred over the full horizontal span of its children's subtrees: every level below it.
- ✅ **Any other parent** is centred over the span of its **children's row** only. Its grandchildren and below don't count, even when they spread out further.
- ✅ Either way, the parent is then kept at least 10 inside the centres of its first and last child.
- ✅ A group of one box is always under its parent's centre.
- ✅ Centring takes the floor of the midpoint.

The evidence for the two cases is in the random trees. In `Trees/Tree27`, box 3's children run from 534 to 2055, but one child's own children reach out to 393. Box 3 is centred over 534..2055, while the top-level box above it is centred over 393..2055. In `Trees/Tree02` the line from box 2 comes down at 1434, the middle of its children's row, 955..1914, not of their subtrees, 533..1914.

✅ **Stem position** (`0x0042` offset 16, measured on a group of three):

- 1 puts the parent over its first child, and 2 over its last, each kept 10 inside that child's centre as above;
- with `0xFFFF` the program doesn't use offset 2 (it only copies it and writes it back): the stem always comes down 21 units left of the last box's outline, for any number of boxes, width and gap measured.

✅ Org Plus offers stems 1 and 2 as style variants: commands 340 and 350, which aren't on this edition's menu, apply style 0 with stem 1 and 2, and 342 and 352 do the same for style 1.

## 7. Levels

✅ Below each parent:

- the **joining line** is `0x0054` offset 10 + the group's `0x0042` offset 6 + *o*/2 below the bottom of the parent's reach (its outline, plus its shadow's room below);
- the group's boxes start `0x0054` offset 12 + *o*/2 below the joining line, measured to their outlines, plus their own shadow's room above.

So with the defaults a box's children start 46 below its outline. For the top-level boxes see §3.2.

## 8. Other layout styles

The style codes and what each arrangement is are in `Notes.md` §5.6. Styles 2 to 6 and 25 (assistants) are in the C# renderer. They were measured on labelled trees built record by record (each box's text is its number, so the program's picture shows where every box went) and checked on 34 random trees whose groups each have a random style (`Samples/Generated/StyledTrees`).

### 8.1 What the column arrangements share

✅ **Rows of boxes.** A column arrangement places its boxes in rows: one a row for styles 2 and 5, two for style 3 and four for style 4. The first row starts where a row-style group's boxes would (§7). Each further row starts below the lowest reach of the row above's subtrees: `0x0054` offset 16 + *o* below it (16 with the defaults), or offset 16 alone for a text list. So a box's whole subtree comes before its next sibling.

✅ **Lines.** Each line comes down from the parent's outline bottom (or, for styles 4, from the joining line) and joins each box at its middle with a short horizontal branch. A box's near edge (outline) is `0x0054` offset 14 + *o*/2 from its line: 23 with the defaults.

✅ **Subtrees and lines.**

- **Crossing the line.** A box's subtree may not cross its line where the line runs: the column moves out until nothing in its subtrees at those heights is nearer the line than the near gap. Lower down, past the line's last box, a subtree may spread under a neighbour.
- **Other columns.** The subtrees on the two sides of a line are packed against each other band by band, as a row's are (§6). A box right of a line **that has groups below it** also clears the whole subtree left of it in its row, by offset 14 + *o*; a childless one only clears what is at its own height. Measured on pairs of two with a row of three under the left box: a childless right box stands the near gap from the line, above the row, but one with a row, column or text list below clears the row (`pp_` cases in the harness test). The same holds right of a fours line: in `StyledTrees/Styled25` a childless box beside a column stands 303 from its neighbour, not 335.
- ✅ **How the program does it** (the column routine, `0x41D011`, read and traced). It keeps a 16-byte needs record per column: left need, width, –, right need. Fours have three: the left column, the two middle columns as one, and the right column. Each column starts the previous one's right need + its own left need right of it.
  - A column's right need is its boxes' width + 2, or the furthest its subtrees reach right at the heights the line runs, + 2.
  - A later column's left need is 44 (twice offset 14), or the furthest its subtrees reach left of their boxes, every row but the last, + 44. Or, when the group's last box is in that column, the gap that box's subtree leaves when packed against the earlier columns with the boxes offset 14 apart: from the earlier box's right, less the box's own reach left. That packing places the earlier columns 22 apart, not 44, so the gap counts again beyond the earlier side's push. `StyledTrees/Styled25`: the right side of a pairs group stands 152 from the line, 151 for the left side's push and 1, not 23.
  - In fours, the middle columns are packed against the first in the same way, so a middle subtree that meets the first column's ends up 22 further out than it needs (`Styled27`).
  - The renderer keeps its band packing and adds these terms (`PlacePairs`, `PlaceFours`).
- ✅ **To what is beside them**, each side of a pairs group, and the boxes of a column, count as a block. The block runs from the side's first box's top down to the lowest of its subtrees that reach the heights the line runs, as far out as they reach. A subtree hanging below where the line ends doesn't make a block. Measured with wide rows under the first or last box of pairs groups of two and four, beside a neighbour's row (`lb_`, `rb_` cases), and in `Styled25` and `Styled27`.
- **Packing.** Subtrees are packed against each other in horizontal bands, at the heights their boxes and lines really are, not by tree depth.
- ✅ **A column's or text list's line** (styles 2 and 5), against what is packed beside it, reaches x + 1 − ⌊*w*/2⌋ (with the usual 24 between, so 22 from its pen's left edge), *w* its pen width; a column of one box with nothing below reaches twice as far, x + 1 − 2⌊*w*/2⌋. Measured with pens of 1, 2, 4, 6 and 8 beside a neighbour's row, under columns of one and two boxes with and without groups below (`lw_` and `fc_` cases), and in `StyledTrees/Styled05` and `Styled18`.
- ✅ **A pairs or fours line** counts as reaching x − 1 on both sides, whatever its pen: a one-box pairs or fours group beside a neighbour's row lays out the same with pens of 1, 2, 4, 6 and 8, and a text list's line, measured the same way, follows the column's rule above instead (`edge_` cases in the harness experiments: text lists, pairs and fours of one to three boxes, on either side of a row, with each pen). ✅ A top-level group's line counts on its left as a column's does, x + 1 − ⌊*w*/2⌋ (x with the default pen): a top-level column or text list (`Generated/Style/Style23`, `Style22`) moves one unit left with a hairline and one right with an 8-wide pen, as the chart is centred on that reach. In rows the two are the same, because a level's boxes share their top and height. A column's boxes, at their own heights, count against a neighbouring subtree wherever they overlap it vertically.

### 8.2 Column (style 2)

✅ One line with every box to its right. The line is at the parent's rectangle left + ⌊(*width* − 6*t*) ÷ 8⌋, with *width* the rectangle's width and *t* the parent's whole border width, outer + gap + inner (0 for none, 1 for a hairline, 2 for the default, 8 for a 4 + 2 + 2 double). With the default border that is round(width ÷ 8) − 2, halves up. Measured for widths of 38 to 848 with every border style but one double (`0x29`), and on charts with up to three boxes below the column. The program's own columns of every border style are `Generated/Border/ColumnBorder1` to `12` (`Lots.opx` with style 2 and each Border Style menu item). The boxes' left edges line up, at the line + the near gap, moved out as §8.1 says.

✅ **The boxes are nearer** by half the line's pen width, ⌊*w*/2⌋ (offset 14 + *o*/2 − 1, 22, with the default pen), when every box of the column but the last has a column or text list below it. Measured with pens 1 to 8: a single box stands 23, 22, 21, 20 and 19 from a line of 1, 2, 4, 6 and 8. A column of one box always is. Measured on columns of two, three and four boxes with columns, text lists, rows, pairs and stacks below different boxes: one nearer only when all but the last have a column or text list (whatever the last has), as in `StyledTrees/Styled27`.

✅ **Under a rounded or octagonal box** the line is at the left of its outline grown by half its outer width, rounded up, on each side, + that rectangle's width ÷ 8, truncated; or, when the shape's corner (§10) for that rectangle is larger, + the corner + 3 (read from `0x423619`). So a narrow box's line stays clear of its rounded or cut corner. Measured with seven borders and four widths for each shape.

✅ **Under a stacked box** (style 6, §8.6) the line is at its rectangle's left + ⌊width ÷ 8⌋: the same rule applied to the rectangle shrunk by 2 on each side, whatever the border. Measured with widths of 51, 198 and 328 and borders of 0, 1, 2, 4 and 8.

✅ **What a box's subtree reaches left of the box** (its overhang), beyond what moving the column out has cleared, the program keeps clear to the left of the line instead. The kept space runs to offset 14 + 1 (23) left of the leftmost reach of the column's subtrees, whatever the borders. That space counts when the chart is centred on the page. So a column whose box has a pairs group below it reaching 50 left of the box is centred as if the chart reached about 50 left of the line. Measured with every border style under a column box over a row of three of three widths: the chart's page offset moves by one or two units with the border width, as this rule says.

### 8.3 Pairs (style 3)

✅ The line comes down from the parent's centre. The first, third, fifth… boxes go to its left, right edges lined up the near gap from it; the second, fourth… to its right, left edges lined up likewise. A group of one box puts it on the left.

✅ **The right side stands off further** when the group's **last** box is on the right and its subtree below it starts well right of the box's own left: the right column is at the line + the larger of the near gap and (that start − the box's left + 1). Measured with a row child centred under a wide box, and with column and text-list children, whose line starts that far in. Only the last box counts: with four boxes a text list below the fourth moves the right side out and one below the second doesn't, and with three boxes (the last on the left) nothing does. The left side has no such rule.

✅ **The last box keeps its own push.** Each right box pushes the right side out as far as it needs to clear what is left of the line, and the side moves with it. But the group's last box, when it is on the right, moves the side only by the bounding-box clearance of §8.1 (a box with groups below clears the whole subtree beside it). Any further push from packing its subtree against the left side's stays with that box alone. The other right boxes stay at the side, and the box's branch still ends there. In a group of four with a fours group below the first box, pairs below the third and a row below the fourth (`dbl_a` in the harness experiments), the fourth box is pushed one unit further than the side, so the childless second box stands one unit left of it, and the fourth box's branch stops one short of it. Traced in the column routine (`0x41D011`): its `OffsetRect` at `0x41DD45` places the last row with the fourth box at its own packed x (197 in `dbl_a`), and the one at `0x41F52F` then moves the right column's other boxes only to the side (196). Checked against all the pairs, column and styled-tree charts.

### 8.4 Fours (style 4)

✅ Two lines hang from a joining line under the parent, at the height a row's joining line would be. The boxes go left of the first line, right of it, left of the second, right of it, then the next row. The two middle columns' widest boxes are offset 14 + *o* apart (24), and the parent is midway between the lines. So with the defaults each line is 12 + its inner column's width + 23 from the parent.

✅ **Small groups.**

- A group of one box is laid out as pairs (style 3).
- A group of two has no second line: the parent goes where it would be, a near gap right of the second box, and the joining line runs from the first line to the parent.
- ✅ **Beside a neighbour**, a group whose boxes have no groups below counts its lines as other lines do (§8.1), and a group of two counts the second line it doesn't draw, under the parent: a row beside it stands 46 from its second box, not 24. A group with any groups below is packed by the column routine's needs (§8.1), which stop at its boxes and their subtrees: a group of two counts no second line, and a group of three counts its second line, which has nothing right of it, only towards the chart's reach on the page, so a row beside it stands one unit past that line. Measured with groups of two, three, five, six and seven boxes, with and without a box below each of the first three, beside a row on either side, with pens of 1 to 8 (`edge_` and `fr_` cases in the harness experiments).

### 8.5 Text list (style 5)

✅ A column (§8.2) of boxes drawn as text alone: no outline, no fill, no shadow. Measured from the window origin and clip rectangle the program sets for each line of text:

- **Lines shown.** Only the template lines from the marker `04` to before the marker `05`.
- **Size.** ✅ Each box is sized to its own text and doesn't take part in sharing widths or heights. It has no top or bottom inset, and its left and right insets are one less than the template's: it is two narrower than an ordinary box (its text + 14 with the defaults), empty or not. An empty box takes the stored size less two in width. Groups below it hang from its left + ⌊width/2⌋, like any box's. So a row of one box under a text-list box reaches two left of it, and a box above that row in a column of several stands 25 from its line instead of 23. Measured on text lists of one to three boxes with rows and columns below different boxes (`tlc_` cases), and in `StyledTrees/Styled06` and `Styled36`.
- **Place.**
  - A box's left is where its branch ends, and its text starts 7 in, aligned within insets of 7 on both sides.
  - The first row's top is the joining line + offset 12 + *o*/2 − 2, and its text starts 1 below that.
  - The next row starts offset 16 (14) below the previous box's subtree.
- **Joins.** The line joins a box at its first line's top + half its height, rounding up (17 for a 33-high line), or at its first line's top when it is empty.
- **Below it.** A group below a text-list box hangs from its bottom like any box's.
- **A column below it.** That column's line is at the box's left + ⌈its text's width ÷ 8⌉, not the formula of §8.2.


### 8.6 Stack (style 6)

✅ A stack (internal style 14) puts its boxes one under another inside a **frame**, hung from the parent by a single line. Measured on labelled trees with borders of 0, 1, 2, 4 and 8, spacing values changed one at a time, and every other style below a stacked box; checked on the style 6 groups of the styled trees.

**The boxes.**

- A stacked box is drawn as its fill alone (with a null pen), without its border or shadow. Its rectangle has no top or bottom inset, and its text starts at its top and its left inset as usual.
- It shares widths with its level, taking and giving them (§4.1), but not heights: it neither takes the level's height nor gives its own.
- For packing it counts as its rectangle shrunk by its border's outer width *o*: by ⌊*o*/2⌋ on the left and top and the rest on the right and bottom.

**Down the page.** With *o*′ = *o* − ⌊*o*/2⌋:

- the frame's top line is where a row's outlines would start, `0x0054` offset 12 + ⌊*o*/2⌋ below the joining line;
- the first box's rectangle starts *o*′ below the frame's top line, and each further one offset 16 + *o*′ below the box above when it has nothing below, or offset 16 + ⌊*o*/2⌋ below the lowest reach of its subtree (the two differ for a hairline);
- the frame's bottom line is *o* below the lowest reach of the last subtree, and counts as the stack's lowest reach;
- a stacked box's own groups hang from its rectangle's bottom: their joining line is offset 10 (+ the group's drop) below it. Their lines start *o*′ above it.

**Across.**

- ✅ **The stack's width** is found with the boxes' rectangles lined up on the left: the furthest any subtree reaches left of its box's rectangle, plus the furthest any reaches right of it. Each subtree is centred within that width, halves to the left, and the parent goes over its middle, halves to the left. The frame's side lines are *o* outside it.
- Usually one subtree reaches furthest on both sides, and the frame is *o* outside the widest subtree. When one reaches furthest left and another furthest right, the frame is wider than any subtree and every subtree is centred in it. `StyledTrees/Styled09`: a stacked box whose pairs reach 466 left of it, and another whose column reaches 302 right of it, make a frame 772 wide, 25 outside the widest subtree on each side. The same rule gives the 3 and 13 outside of `Styled26`, `Styled33` and `Styled34`. Read from the column routine (`0x41D011`): each stacked box's record holds its subtree's right and left reach (`+0x14`, `+0x18`) from its rectangle's left, plus *o*; the frame's band is the largest of each (`0x420715`), drawn at `0x436BF7`.
- Boxes beside a stack are packed against its frame's lines as against outlines: 24 from them with the defaults.

**Drawing.**

- The frame is drawn as a box border would be, along its four lines, with the first box's border: its width, colour and dashes. With no border there is no frame.
- The parent's line is a single line from its outline bottom (a stacked parent's, as above) to the frame's top line, at the parent's centre, with the group's pen and clip.

✅ **Every box over a column or text list.** Then the frame is ⌈*o*/2⌉ outside, not *o*: one nearer on each side, two at *o* = 4. One box among others without a column keeps *o*. Measured with stacks of one, two and three boxes and 1 and 2 point borders.

✅ **Hairline stacks.** The stack's width counts its subtrees' right side at their outlines, one short of their reach, when a subtree sets it; the parent still goes over the middle of the reaches.

### 8.7 The rest

✅ **The column routine's sides.** The column routine (`0x41D011`) keeps, for each box, the space it needs on its left and on its right, and places the vertical line in the gap between column groups. A single-column style puts the gap (`0x0054` offset 14, plus half the line's thickness) on the box's left when a per-style flag is set and on its right otherwise. The flag is set for internal styles 4, 6, 12 and 13, so file styles 2 and 5 hang their boxes to the right of the line; the Org Plus-only single-column styles without the flag (such as internal 16) are their mirror images, with the boxes to the left.

✅ **Assistants and co-managers**, measured from `Samples/Generated/Structure`:

- ✅ **Assistants** (style 25) are kept as a group of their own below the parent: the assistants, then a **silent position**, a box that isn't drawn. The parent's other children are a group below the silent position. Measured on trees built record by record (`orgharness.trees` writes assistants as the program does, which `trees.build` was checked against with the program-written samples):
  - The assistants are laid out as pairs (§8.3) on a line down from the parent's centre: the first on its left, the near gap from it, the second on its right, and so on in rows.
  - The gap above the group comes from its **first box's own** `0x0054` offset 10, which the program writes as 0 for assistants. So an assistant's top is 0 + *o*/2 + offset 12 + *o*/2 = 24 below its parent's outline, where a row's would be 46. The same goes for any group: offset 10 above it is its first box's.
  - The silent position has no size and stands on the line, from the last assistant's middle down to the lowest reach of the assistants' subtrees. The parent's other children hang from it as from any box: their joining line offset 10 + *o*/2 below that reach, centred on the line, and their stem or single line carries the line on from the last assistant's middle.
  - So the line runs on to them, and the assistants' subtrees clear it all the way down, not just to the last assistant's middle.
  - Assistants can have assistants, and a chart's top group can be assistants (`Samples/Generated/Style/Style28`).
- Co-managers (style 34) are a row like style 0, hung from the parent's joining line. A second joining line, `0x0054` offset 12 + *o*/2 below them, links the middles of their bottom edges: a rise from each one's outline bottom, clipped there as a stem is, and the line in pieces between their centres, split at the parent's stem. ✅ The segments are numbered as a row's, then the rises, then the second line's pieces: 0–4 and 5–8 for two co-managers (measured by hiding each in turn). The renderer draws them.
- ✅ **The groups below the co-managers** hang from this second line under the parent's stem, whichever co-manager the file names as their parent (it names the first; Notes.md §3.2). Measured on trees built record by record (`trees.build` writes co-managers as the program does, checked against `Structure/CoManagers`):
  - their joining line is the group's offset 10 below the second line, and a group of one hangs from it as from an outline 1 above it, so its top is 45 below the line;
  - the stem, or a group of one's single line, starts on the second line;
  - the group is centred on the stem by its own row, even under a top-level box, and the parent and co-managers stay centred over the co-managers, so a group whose boxes have their own children can stand off to one side of its subtrees;
  - they are a level below the co-managers for shared sizes.

✅ **Stacked spacing.** `0x0054` offset 16 is added between boxes that a style stacks in a column. For internal styles 4, 9, 13, 14, 18, 19, 28 and 33 the program keeps a separate value for this, which offset 16 is written from and read into.

## 9. Connecting lines and connectors

✅ **Connecting lines**, measured on all 209 row-style charts. A group's lines are drawn after the chart is laid out, from the box positions:

- **A group of one box** hangs from a single vertical line, from the middle of the parent's outline bottom to the middle of the child's outline top.
- **A larger group** has three parts:
  - a **stem**, straight down from the parent's centre, from its outline bottom to the joining line;
  - the **joining line**, at the height of §7, from the first child's centre to the last child's;
  - a **drop** from the joining line to each child's outline top, at the child's centre.
- **The joining line is drawn in pieces**: one for each gap between neighbouring children, with the gap the stem meets (the first one with left ≤ stem ≤ right) split in two at the stem. So three children under a centred parent give pieces 406..612, 612..612 (no length, not drawn) and 612..818.
- **Top-level boxes.** When the root group has more than one box (co-workers at the top), they hang from a joining line too. It is at the anchor (§3.2): top + `0x0054` offset 10 + the group's drop. The stem position is where a parent would be centred over them (§6): over the top boxes themselves, not their subtrees (in `Co6` the joining line splits at 629, midway between the first and last top boxes' centres, though the first box's subtree reaches further left). No stem is drawn above it.

✅ **Column arrangements' lines** (styles 2–5), in the program's drawing order:

1. The line from the parent down: to its first box's middle for styles 2, 3 and 5, or a stem to the joining line for style 4. A root group's column starts at its first box, with nothing above; a single box at the top has no lines at all, though its group is a column (`Generated/Connector/Column…`).
2. A branch from the line to each box's near side, at its middle: from the line to a box on its right, from a box's right edge to the line on its left.
3. Each line's pieces from one box middle to the next (from the joining line, for style 4).
4. For style 4, the joining line from the first line to the stem and on to the second.

Some pieces are drawn twice, once each way: the line down to a row of two, and style 4's joining line. They print the same pixels.

✅ **Their segment numbers** follow that order, measured by hiding each segment in turn on groups of three (column, pairs, text list) and five (fours): 0 the line down, then a branch to each box, then the line's pieces. In a column, pairs or text list the line down ends at the first box's middle, and each later row adds a piece. In fours each line has one piece **a row** of the group, starting at the joining line, and the number is kept where that line has no box in the row. So fours of five are: 0 the stem, 1–5 the branches, 6–7 the first line's pieces, 8–9 the second's (9 not drawn), and 10–11 the joining line.

✅ **Segment numbers.** The segments are numbered in the order the program keeps them. This is the numbering a lines section's `ItemIndex` refers to (`Notes.md` §3.2):

- 0 is the stem;
- 1 to *n* are the drops to the *n* children, in order;
- *n* + 1 onwards are the joining line's pieces, from left to right, the stem's gap counting as two.

A group of *n* ≥ 2 children has 2*n* + 1 segments. Measured on groups of one to four children by turning each segment's line off in turn: with three children, segment 5 is the piece of no length.

✅ **Pens.** A group's lines start from the canvas default line (`0x0056` in the canvas section). In the group's lines section:

- the last entry for segment 0 sets the **thickness and colour of every segment**;
- each entry sets the **style of its own segment** only: style 0 hides it;
- an entry for another segment changes nothing else, and one numbered at or beyond the group's segment count (`0x0042` offset 10) is ignored.

A solid line is printed as one line with a pen of the line's thickness and colour. Measured by giving each entry its own thickness and style.

✅ **Line shadows** (`0x0093`, the group's own or the canvas default; the layout of `0x0092`). Each segment's shadow is copies of it, in the line's pen, drawn before it:

- a drop, tapered, flared, raised, sunken or outline shadow: one copy moved by the offsets, in the shadow colour;
- a block: a copy at each step k = 1…n towards the offsets (k/n of each offset, truncated; n the larger offset), in the shadow colour;
- a raised frame: those steps in the shadow colour, then the steps the other way (−k/n) in the second colour; a sunken frame swaps the colours. A frame's copies keep the ends that meet boxes where they are (a stem's start, a drop's end, both ends of a single line, a branch's end), so a line from box to box only moves across.

A copy is clipped as the segment is, from its own ends. Measured with every type and offsets (1, 1), (3, 2), (−2, 1) and (0, −3) on `Lots.opx`, and on `OPS/3DGOLD.OPS` (a raised frame of 1: white left, dark grey right).

✅ **Connectors and drawn lines** take shadows the same way (`0x0093` after their `0x0056`; a connector without one has the canvas default). A connector's copies are its whole path moved, piece by piece with their clips; a frame's keep the path's first and last points, the ends on boxes, where they are along their pieces. A drawn line's copies are the line moved, clip and all, frames included. Measured with every type and three offset pairs on connectors bottom to bottom, top to top, left to right and bottom to left between boxes in a row, and on horizontal, vertical and diagonal drawn lines.

✅ **Arrowheads take their line's shadow**: a copy of the head, filled in the copy's colour, for each of the line's copies, moved as the line's end is (so a connector's frame copies don't move along the end's piece). Measured with every type and three offset pairs on heads at one and both ends of a drawn line and of a connector; `Generated/Arrow/LineShadow…` and `ConnectorShadow…` keep a drop, a block and a raised frame.

✅ **Line patterns** (the line painter `0x42C754`), measured on dashed and dotted borders. The painter takes a unit equal to the pen width, kept between 2 and 6. It draws a patterned straight line as one GDI line per dash, clipped to the dash:

- **Dashes.** A dash is 3 units and a dot 1, each followed by 1 unit off. They are counted from the line's left or top end, whichever way the line is drawn, so a dashed box's bottom edge runs left to right and its left edge top to bottom. The pattern stops 1 unit short of the far end, cutting the last dash there.
- **Each dash** is drawn as a line from the line's start to the dash's end, after `SaveDC` and `IntersectClipRect` with a band from the dash's start to its end. `RestoreDC` then puts the pen back at the line's start for the next dash.
- **The end.** A last solid unit, from 1 unit before the end to the end, closes the line, so a box's corners are always drawn.
- **The band** reaches 100 to each side of the line. The first dash's band also starts 100 before the line, and the last unit's runs 100 past its end, so the line's round ends are kept.

So a dashed 1 pt top edge from 534 to 690 is dashes 534–540, 542–548 … 678–684, a short dash 686–688, and the solid unit 688–690. Each straight segment starts the pattern again.

✅ **Clipping at boxes.** A connecting line that meets a box is clipped at the box's outline, so the pen's round end doesn't reach into the box:

- a stem is clipped from the parent's outline bottom to 100 below the joining line;
- a drop is clipped from 100 above the joining line to the child's outline top;
- a group of one box's single line is clipped from the parent's outline to the child's.

Each clip also reaches 100 to the sides. The joining line's pieces aren't clipped. In the column arrangements:

- the line down from the parent is clipped at the parent, as a stem;
- a branch is clipped at its box's side, with the margin past the line;
- the pieces between box middles aren't clipped.

✅ **Patterned connecting lines** are dashed or dotted as §9's line patterns say, each dash's clip narrowed to the line's own clip at a box.

✅ **Arrowheads** (`0x0094`), seen by adding the records to lines and connectors the program drew:

- End 0 is the start of the line as drawn: the first point of a drawn line, or the start box of a connector (`0x0055` offset 2). End 1 is the other end.
- On a group's connecting lines, end 0 is a segment's upper end and end 1 its lower end, so `{end 1, item n}` puts a head on child *n*'s drop, pointing at it.
- The head is a filled triangle with its tip on the line's end point (read from `0x458126`). With *w* the line thickness, at least 2, its two corners are 5*w* from the tip, at asin(⌊5*w*/2⌋ ÷ 5*w*) either side of the line (30° for an even *w*). With θ = atan2(*y*₂ − *y*₁, *x*₁ − *x*₂) for the line from (*x*₁, *y*₁) to (*x*₂, *y*₂), each corner's offsets are 5*w* cos(θ ± that) and 5*w* sin(θ ± that), truncated: added to the end's tip (the sine subtracted), or taken from the start's (the sine added). The polygon lists the tip, the + corner, then the − corner. So on a horizontal line the head is ⌊4.33*w*⌋ long and 2.5*w* each side: a 1 pt line (thickness 2) gets a head 8 long and 10 wide, a 6 pt line (12) one 51 long and 60 wide. The program works in the FPU's extended precision, so a sine of 30° comes out a whole 5 where doubles give 4.999…; the renderer takes anything within 10⁻⁹ of a whole number as it. Measured on horizontal and vertical lines with pens 1 to 12, on 34 sloped lines, and on 400 random diagonal lines (1 to 600 each way, pens 1 to 12, either diagonal, heads at one or both ends): every head and line matched, so no slope has yet needed more than that tolerance.
- The line itself stops inside the head rather than at the tip.

✅ **Connectors** (`0x0055`) are elbow lines of up to three movable middle segments. Each segment offset places a segment at that distance from the edge it is measured from. Before drawing, the program swaps the two ends so the higher-priority anchor side comes first: top, then bottom, left, right, any.

✅ **Connector routes**, measured on the program-written samples in `Samples/Generated/Connector`, and on every pair of sides between boxes in rows, pairs, fours and columns and between boxes at different levels, by setting the record's fields, with offsets of 18 and with unequal ones (10, 30, 25 and 25, 7, 12). The program-written samples are two boxes side by side in a pairs group, and two boxes one above another in a column (`Column…`; the program refuses a drag to the lower box's top). The renderer matches the program on all of them. The ends are those after the swap above, the first drawn from:

- **The offsets go to the path's movable segments in order**: a path of three gets the three offsets, one of two the first and second, one of one the first.
- **Ends.** A top or bottom end leaves from the middle of the outline's top or bottom; a left or right end from the middle of its side. Each runs out to a **stub**: the first offset for the start, the third for the end. **Two ends on the same kind of side** aren't swapped, but the outer of them (the higher top, the lower bottom, the further left or right side) takes the first offset and the other the third.
- **Two tops or two bottoms** are joined across the first offset beyond the outer of the two. **A top and a bottom** cross at the start's x + the middle offset: so 18, 114, 18 between a bottom at 498 and a top at 726 puts the crossing at 612. **A bottom above a top** (they face each other) is joined across the first offset below the bottom.
- **On boxes one above another** (overlapping across), a top or bottom and another that don't face each other go round the right of both: out to their stubs, and down or up the middle offset beyond the further right outline. So 10, 30, 25 from a bottom at 404 to a bottom at 458 below it, both boxes' right edges at 725, runs 404 → 429, across at 755, then 468 → 458: the lower bottom is the outer and takes the 10.
- **A top or bottom with a side:** when the side end is beyond the start's stub and the start is beyond the side's stub, one corner joins them (from a bottom straight down to the side's height, then across). Otherwise the path runs from stub to stub: out from the start, across to the side's stub (the **second** offset out, as the path has two movable segments), then to the side.
- **Two sides:** at the same height and facing each other, one straight line; facing each other at different heights, they turn the first offset out from the end. When the outer end's stub is beyond the other end's edge (outwards from it) and the other end's height is clear of the outer box, the path turns at that stub and runs in. Sides of boxes one above another cross between the boxes, the middle offset from the start towards the other end. Otherwise the path goes round below both boxes, the middle offset below the lower outline.
- **Clips.** A piece that meets a box is clipped at the box's edge, with 100 to the sides and past its other end, as connecting lines are; the pieces between aren't clipped.
- **Arrowheads** are as §9's, and the line stops one pen width short of a headed end (1 for a hairline, 12 for a 12 pen), its clip with it.

✅ **Sides taken by a box's own lines.** For each end the program marks the sides of the box that the box's group's connecting lines use (`0x44EFF8`, by the group's internal style), and moves a connector off them by 4. A top or bottom end moves towards the other end (to the right when the two are one above the other, the way the route goes round): the end drawn to when its own side is taken, the end drawn from when its box's top is, whichever side it leaves from. So a connector drawn from a column box's taken bottom stays at the middle, but one drawn to it moves:

| Group style (file) | Sides taken |
|---|---|
| 0 rows | top |
| 3 pairs, 4 fours, 25 assistants | the left of the first, third… box, the right of the second, fourth… |
| 2 column, 5 text list | left |
| 34 co-managers | top and bottom |
| 6 stack | none |

A box with groups below also has its bottom taken. Then:

- a top or bottom end on a taken side moves 4 along it towards the other end, and the end drawn from moves so too when its box's top is taken. So between two boxes in a row two tops both move inwards, and a bottom start moves 4 towards the other box (in `Connectors/Co7`, from 629 to 625);
- a side end on a taken side moves 4 towards the route's next turn (down or up);
- a route round below from a taken start to the other kind of side (left to right) is 4 lower, and a straight line to a taken side is 4 lower at both ends.

✅ **Boxes one above another** take the routes of §9's list above: round the boxes' right side, or between them. All 16 pairs of sides match, with offsets of 18 and unequal ones, from the upper box and from the lower.

## 10. Drawing

✅ **Order.** The program draws the chart in one walk:

1. the title;
2. the root group's own lines, when it has several boxes;
3. each top-level box in turn.

A box is drawn after everything below it. For each of its groups in turn, the group's connecting lines are drawn in segment order (§9), then the group's boxes, each in the same way. Then the box itself: its shadow, its fill, its text and its border (the outer line, then the inner line). So boxes overlap their shadows, and a box's text sits under its own border.

✅ **Boxes.**

- A box is filled with its fill colour (`0x0051` offset 28): a filled polygon the size of its outline, with a null pen and a solid brush. The brush's colour is palette-relative (`PALETTERGB`, high byte 2).
- **The border** is drawn over the fill as four lines along the outline: top left to right, right top to bottom, bottom right to left, then left bottom to top. Their pen is the border's outer width and colour: 1 for a hairline, 2, 4, 6 or 8.
- **A double border** adds four lines of its inner width. They lie inside the outer line by half the outer width + the gap + half the inner width: 5, 6 or 7 for the six double styles (measured; all their widths are even).
- **A dotted or dashed border** is drawn with the pattern of §9, edge by edge.
- A fill with the default flag (flag byte 1, `Notes.md` §1.1) isn't painted at all: only the border's four lines are printed (`Generated/Colour/BoxDefault`). An explicit white fill (flag 0, as in every program-written chart) is painted.
- The shape (`0x0053` offset 4) is a rectangle, a rounded rectangle or an octagon. A rectangle's **corner** is its shorter side × 0.25 (rounded) or 0.2 (octagon), the factor at most 0.4, truncated and rounded up to even (`0x42D580`). Every outline of the box, its fill and its shadows follow the shape:
  - **a rounded box's fill** is a `RoundRect` with a null pen over the outline (its right and bottom one past it), its corner ellipse twice the corner of the outline grown by the outer width;
  - **a rounded outline** is four `Arc`s, anticlockwise, then four lines between them. With *d* twice the corner of the line's own rectangle (l, t, r, b) and *h* = *d*/2, the arcs are the circles in its corners, from (l + h, t) to (l, t + h) and so on round; the top line runs from (r − h, t) to (l + h − 1, t), the right from (r, b − h) to (r, t + h − 2), the bottom and left likewise, one short at the top. A double border draws its inner line first, and the outer line's circles are the inner's grown by the inset (§10 Boxes);
  - **an octagon** is cut by the corner of each outline along both edges: the fill a polygon with a null pen, each outline a polygon with a null brush, the outer line first;
  - **a dotted or dashed** shaped border draws each arc or cut solid, clipped to its corner square reaching 100 outwards, and each straight edge patterned (§9) from a unit clear of the corners, with clips that stop at its ends;
  - **shadows** are outlines and fills of the same shape at their offsets, an octagon's corner taken from each copy's rectangle.
  Measured on `Generated/Shape`: both shapes with every border style, every shadow and the dotted border line, and both on `Lots.opx`.

✅ **Text.**

Measured on all 209 row-style charts:

- **Lines.** A line of one field is drawn as one string (its style runs one after another, §4). A line of several fields (✅, `Generated/Text/TwoFieldsOnALine`, `ThreeFieldsOnALine`, `FieldsSpread`) splits the text width into equal shares 1 apart, (width − (*n* − 1)) ÷ *n*, and each field is aligned within its own share; for the box's width such a line counts *n* × its widest field + *n* − 1. So "Name" and "Title" alone make a box 151 + 16 wide, with "Title" centred in the right half, and two short fields in a box made wide by another line sit in its two halves. The line is as tall as its tallest font's cell + 2, and its baseline is that font's ascent below the line's top. The first line's top is the box's rectangle top + the top inset, so the first baseline is 87 + 8 + 25 = 120 for a box whose outline starts at 86.
- **Alignment.** Each line is aligned between the insets as its first field's text-style property `0x07` says: 1 centre, 2 right, anything else left. Centring takes the floor: "Name" (75 wide) in a 154-wide box starts at its left + 8 + ⌊(138 − 75)/2⌋.
- **Drawing.** Text is drawn with `SetTextAlign` 24 (baseline, left) at the computed x. The font is created with the chart's face name (Windows substitutes a face it doesn't have, §2), −2 × the point size, weight 700 for bold or 400, the italic and underline flags, and the text colour (property `0x03`).
- **The title.** Part 1 is centred between the margins, and across as many pages as the chart is wide (§3.1). Its lines are separated by carriage returns, and each takes the cell height + 2.

✅ Wrapping fields and lines of several fields are in `Generated/Text` (made by edit: no menu sets them in this edition), which the program wrote and the test covers.

✅ **Lines inside boxes** (template opcodes `02` and `03`) are drawn by the box painter (`DrawPosition`, `0x431EDC`) after the field's text:

- for `03`, a horizontal line at the bottom of the field's row, 2 units lower for the full-width form;
- for `02`, a vertical line 2 units to the right of the field.

✅ **Shadows**, from the two painters: `0x42F614` for types 1–4 and 9, and the border painter `0x43006B` for types 5–8. "Shape" means the box's outline, including a rounded or cut-corner shape. (*h*, *v*) are the offsets, and *n* is the larger of |*h*| and |*v*|. The outlines of types 2–8 are drawn with the border's own widths and line style.

| Type | Drawn as |
|---|---|
| 1 | **Drop shadow**: one filled copy of the shape in the shadow colour, moved by (*h*, *v*). ✅ It is printed as a filled polygon the size of the outline, with a null pen, moved by *h* + sign(*h*) and *v* + sign(*v*): (−5, +5) for offsets (−4, 4) |
| 2 | **Block**: *n* outlines of the shape in the shadow colour, each moved one step further towards (*h*, *v*), so the box looks extruded. ✅ Outline *k* (1 to *n*, nearest first) is the box's outline moved ⌊*k* × *h* / *n*⌋ and ⌊*k* × *v* / *n*⌋ (truncated towards 0) |
| 3 | **Tapered**: *n* outlines, each moved one step further vertically and narrowed by the same step on the left and right. ✅ Outline *k* is moved *k* × *v* / *n* and narrowed by *k* × \|*h*\| / *n* each side, truncated |
| 4 | **Flared**: as 3 but widened. ✅ Outline *k* is moved *k* × *v* / *n* and widened by *k* × \|*h*\| / *n* each side, truncated |
| 5 | **Raised**: ✅ outline *k* moved by *k*/*n* of (*h*, *v*), truncated, in the shadow colour, and moved by *k*/*n* of (−*h*, −*v*) in the secondary colour, for *k* = 1 to *n*; then the border |
| 6 | **Sunken**: ✅ as 5 with the two colours swapped |
| 7 | **Raised frame**: ✅ as 5, but each outline is grown rather than moved: by the step on the sides the offsets point to (right and bottom for positive offsets) in the shadow colour, and on the other sides in the secondary colour |
| 8 | **Sunken frame**: ✅ as 7 with the two colours swapped |
| 9 | **Outline**: ✅ one copy of the border's outline moved by (*h*, *v*), unfilled, in the shadow colour (and its inner line, for a double border, in the secondary colour) |

Measured with offsets (2, 2), (4, 2), (−2, 3), (3, 1), (1, 3), (2, 5) and (5, −2) on charts of two boxes.

✅ **The title.** Part 1 of the chart title is centred between the left and right margins, with its baseline 4 + its font's ascent below the top margin. It doesn't move with the chart's anchor.

The title layout routine (`0x4D3558`) also places the other parts:

- part 1 gets the page width less the side parts' width *w* on each side;
- parts 0 and 2 get the *w* at each side;
- parts 3–5 go at the bottom of the page area: its top + page height − their height − 4.

In this edition *w* is 0 and the side parts' height is forced to 0 (`Notes.md` §4.4 `0x4009` explains why a writer must leave them empty).

✅ **The chart frame** (`0x0095`, `0x0096`):

- Its rectangle runs from the left and top margins to the page width and height, less the right and bottom margins.
- It is enlarged by the border's own widths, and drawn with the same painters as a box border and shadow.
- It isn't drawn when its border style is 0, as in every sample, or when it would fall outside the printer's printable area.

✅ **Drawing shapes** (`0x400E`, `Notes.md` §3.3), measured on every sample with shapes (lines, rectangles, text boxes and pictures, from this edition and later ones) and by adding arrowheads and pens to drawn lines. They don't move any box. With *o* the shape's border's outer width and *o*′ = *o* − ⌊*o*/2⌋:

- ✅ **The page edge.** A shape is moved, not resized, to stay 6 inside the page: stored at any left from 0 to 6 it is drawn at 6, and one stored at 2000 is pulled back until its right is 6 from the page's right.
- **Rectangles** (type 1). The border is drawn inside the stored edges: ⌊*o*/2⌋ in on the left and top, *o*′ on the right and bottom. So a 1 pt rectangle stored 190..490 has its border lines at 191 and 489.
- **Text boxes** (type 2).
  - **Size.** One that doesn't wrap (text-style property 6 clear) is sized to its text: its right is its left + its widest line + 8. One that wraps keeps its stored width, and breaks its lines between words, or within a word too long for the width. Either grows down to its top + 8 + its lines.
  - **Outline.** *o*′ outside its left and top and ⌊*o*/2⌋ outside its right and bottom; its fill (unless the default), shadow and border are drawn there as a box's are, the later builds' stepped shadows included.
  - ✅ **With no border** (border style 0) a text box has none, unless it has a shadow, a shadow record or the border record's summary of one (`Notes.md` §4.6 `0x0053`): then it gets a 2-wide border, and its shadow is drawn with it. A rectangle with border style 0 still gets a hairline. Measured with drop and block shadows, with the summary cleared and set, on `TextBox/TextBox` and `TextBox/Shadow/ShadowBottomLeftBevel`.
  - **Text.** Its text starts 4 in and 4 down, each line its font's cell + 2 high, aligned in the width less 8.
- **Lines** (types 3, 4 and 5) use their own `0x0056`, or the canvas default line. ✅ Their pen, and a connector's, is the thickness rounded down to even, at least 1 and at most 12: 0 and 1 draw 1 wide, 3 draws 2, 13 and 14 draw 12 (measured with every thickness from 0 to 14). A group's connecting lines take the thickness as it is.
  - A horizontal line runs from the stored left to the right at the top + ⌊pen/2⌋, and is clipped to its length with 100 to each side. A vertical line likewise down from the top, at the left + ⌊pen/2⌋.
  - A free line runs corner to corner, from the top left to the bottom right with diagonal flag 0 and from the bottom left to the top right with flag 1, unclipped.
  - ✅ A free line under 10 wide or tall is first made 10 that way, from its top left, when the file is loaded (`0x44803B`), and the mouse does the same when one is drawn (`0x448F0C`); one under 10 both ways isn't kept (`Notes.md` §4 `0x0083`). So a line stored 190..490 across and 300..303 down runs from (190, 300) to (490, 310). Found by 15 of 400 random lines that missed by this, and measured on lines 1 to 9 thick or wide (`Generated/Draw/LineThin` and `LineShallow`).
- **Arrowheads** on drawn lines (`0x0094`, §9): the head's corners are as §9 says, on any slope, and copies of it go with the line's shadow. The line stops ⌊2.5 × pen⌋ short of a headed end, with the pen width as it is (2 for a hairline's 1), and its clip stops with it. Measured with pens 1 to 12 on horizontal lines, on 34 sloped lines and on 400 random ones.
- ✅ **Patterned lines on a slope** aren't cut the way §9's straight ones are (read from the line painter, `0x42C754`, and measured with dashes and dots 1 to 12 wide on 66 slopes). With *w* the pen width (not kept between 2 and 6), a dot is *w* long and a dash 3*w*, each followed by 2*w* off; *L* is the line's length and *n* = ⌊*L*⌋; a point *a* along the line is the start plus *a* × the unit direction, each offset truncated:
  - the pen starts at the line's start; while *n* − *k* is beyond the distance so far (*k* the piece's length, but 3 when *w* is under 3), a piece is drawn from the pen to the point a piece further on;
  - then the gap is added: if that runs past *n* − *k*, the pen stays where the piece ended; otherwise it moves to the next piece's start;
  - last, one line is drawn from the pen to the point *n* along, even when that has no length. So the last dot or dash merges into that end, or the last gap is drawn solid.
- **Pictures** (types 6 and 8) print only their bitmap, below.

✅ **Pictures.**

- A pasted bitmap is drawn with `StretchDIBits`, 4 view units inside the shape's rectangle, one view unit per pixel, scaled down to fit 720 × 576 if larger.
- A picture shape is drawn to its `0x0083` rectangle.
✅ **Anchored shapes** (`0x0097`, `Notes.md` §4.8) of every type:

- The shape, with the room its shadow reserves (as a box's, §5.2), is centred on its box's rectangle's centre plus the anchor's offsets (6 and 10), whatever its stored position. A text box is sized first.
- Along each axis on which it then lies wholly clear of the box as big as it was when anchored (the anchor's offsets 14 and 18, centred the same way; touching counts as overlapping), it moves out by half what the box has grown since, truncated, so it keeps its distance from that edge of the box. The box's size here is its outline's plus its outer width. So a 300-wide rectangle anchored 221 left of a box stored as 140 wide, now 158, is drawn 9 further left, and one 220 left isn't moved.
- Then it is kept on the page as an unanchored shape is.

Measured on rectangles, straight and diagonal lines, lines with arrowheads and text boxes with and without shadows (every shadow type moves an anchored text box by just its room), against boxes with no border, a hairline, 2, 6, a double and a thick double, with offsets up to 500 each way and stored sizes from 0 to 300 (`Generated/Draw/AnchoredRectangle` and `AnchoredLine`).

✅ **Kept on the page** with what a shape reaches beyond its rectangle: a rectangle's or text box's shadow its room (as a box's, §5.2: every shadow type moved a text box at the corner by just that), and a line with an arrowhead at either end ⌊2.5 × its pen⌋ + 1 across it (above and below a horizontal line; the tips are on its ends), the length the line stops short of a head (3, 6, 11, 21 and 31 for pens of 1 to 12, at the top and the bottom of the page). A text box, whose border is drawn outside it, is also kept in by its border's whole outer width on every side, so the whole pen stays 6 inside: with a 2-wide border its rectangle is at least 8 from the top and left, with a 6-wide one 12 (measured with borders of 1, 2, 4, 6 and 8 at all four edges); a rectangle's border is drawn inside it and adds nothing. Anchored or not. ✅ **Stored edges below 0** (no menu makes them; anchored shapes keep the rules above): a shape stored wholly above or left of the page (its bottom or right below 0) goes to the far side, 6 short of it; a line or rectangle stored partly above or left of it is stretched from 6 in to 6 short of the far side, so a rectangle with its top at −1 runs the page's height; a text box stored partly off is moved like any other, and one sized wholly off (its bottom or right at 0 or less) isn't drawn at all. Measured on rectangles, straight, diagonal and arrowed lines and a text box, with tops from −1 to −300 and lefts from −10 to −301.

## 11. The C# renderer

The namespace `OrgPlusChartReader.Rendering` turns a parsed `OrganizationChart` into a laid-out chart.

| Type | What |
|---|---|
| `Chart` | The chart as the program holds it, built from the records in one pass. Groups and boxes are kept in flat arrays that refer to each other by index; each box has its record, layout, border, shadow and fields with their resolved text styles. It also holds the canvas defaults, fonts, templates, page setup and title parts. |
| `FontCatalog`, `FontFace`, `FontSize` | GDI-compatible text measurement from TrueType files (§2). A face's widths are read once into a 256-entry table indexed by Windows-1252 byte, so measuring a string is a lookup and an add per character. Faces are cached. |
| `TrueType` | Reads the `head`, `hhea`, `hmtx`, `OS/2` and `cmap` tables, choosing the character map in the order fontTools' `getBestCmap` does, as the harness does. |
| `ChartDrawing` | §10: `ChartDrawing.Draw(chart, layout)` lists the primitives the program draws, in its order. Each is a filled rectangle, polygon or rounded rectangle, a line or arc with its pen width, colour and clip, a polygon's outline, or a string. |
| `ChartRaster` | Pixels from the primitives, by GDI's rules (below): `ChartRaster.Render(layout, drawing, fonts, dpi)`, and `ToPng()`. `OrgPlusChartDumper chart.opx --png out.png [--dpi n]` draws a chart. |
| `ChartLayout` | §3–§9 and the text of §10. `ChartLayout.Compute(chart, fonts, pageWidth, pageHeight)` gives each box's rectangle and drawn outline (`Boxes`), each connecting-line segment with its number and pen (`Lines`), each stack's frame (`Frames`), each drawing shape's rectangle and outline (`Shapes`), each connector's path (`Connectors`), and every string with its baseline position and font (`Texts`). |

**Performance** (Release build, Apple silicon; timings vary by about a quarter from run to run). Over all 365 samples, parsing takes about 22 µs a chart, building the `Chart` 13 µs, the layout, with its lines, frames, shapes, connectors and text, about 19 µs, and the drawing's primitives about 3 µs. On large charts built record by record:

| Chart | Parse | `Chart` | Layout | Drawing |
|---|---|---|---|---|
| 1,111 boxes, 10 wide and 3 deep (288 KB) | 3.3 ms | 1.8 ms | 1.5 ms | 1.1 ms |
| 3,001 boxes in one row (745 KB) | 12 ms | 1.5 ms | 1.9 ms | 1.6 ms |
| a chain 402 deep (118 KB) | 0.6 ms | 0.4 ms | 1.5 ms | 0.1 ms |

How the layout keeps those costs down:

- Packing is linear: each box's centre is held relative to its parent while subtrees are packed, and resolved in one pass down the tree.
- Only the contours grow with depth.
- Text measurement allocates nothing: each face's widths are pre-scaled per size and cached, the layout keeps the sizes it has resolved by font index, size, bold and italic, and characters map to Windows-1252 bytes through a table.

Parsing is now the largest cost, because the reader copies each record's payload into its own array and makes an object for it.

✅ `LayoutTests` checks the layout against the goldens, which record every primitive the program printed with its pen, brush or font. The goldens hold the whole of each chart (§1), so every page is compared. It covers every chart in the goldens, whose groups are all in styles 0, 2 to 6, 25 (assistants) and 34 (co-managers), drawing shapes, connectors, text shadows, style runs, rounded and octagonal boxes and anchored shapes included: 442 charts. The renderer matches the program exactly on all of them, on four counts (the first two leave out shaped boxes, whose outlines aren't rectangles):

- **Box outlines:** every outline it computes is printed, as a rectangle or as four lines, and every rectangle printed is a box or a drop shadow.
- **Connecting lines:** every line printed that isn't the edge of a rectangle, with its pen's width and colour.
- **Text:** every string, at its position, in its font and colour.
- **The whole picture** (`ChartDrawing`): every fill with its colour, every arrowhead, every rounded rectangle and arc, every line (borders, double borders, dashes and dots, stepped shadows, connecting lines, connectors and drawn lines) with its width, colour and clip, and every string. The program's primitives are compared as a set; the order of §10 was read from the program but isn't compared.

🟡 **Pixels** (`ChartRaster`). The primitives are drawn in the order of §10, by GDI's documented rules, not yet compared with what Windows paints (the harness records GDI calls, not pixels):

- the page is mapped as `MM_ANISOTROPIC` maps it, each coordinate scaled to the device and rounded, halves away from zero; a pen's width is scaled the same way;
- a fill (a box's polygon, a `RoundRect`, an arrowhead, a glyph) paints the pixels whose centres are inside it, counting its top and left edges and not its bottom and right ones, so a rectangle from (*l*, *t*) to (*r*, *b*) paints *l* to *r* − 1 and *t* to *b* − 1; arrowheads are filled alternately (`SetPolyFillMode` 1), glyphs by winding;
- a pen one pixel wide or less is cosmetic: the line is stepped pixel by pixel, without its last pixel, as `LineTo` leaves it;
- a wider pen is geometric, with round ends and joins, centred on the line: the widened line is filled by the same rule, so along *y* = 10 a 2-wide pen paints rows 9 and 10, and a 3-wide one rows 8 to 10;
- a clip rectangle leaves out its right and bottom edges, so a clip cuts a round end off square;
- an `Arc` runs anticlockwise round the ellipse in its bounds, from the ray through its start point to the ray through its end;
- text is drawn from the TrueType outlines (`glyf`), unhinted and not antialiased, each character at its GDI advance from the last, on the baseline; an underline is the `post` table's position and thickness.

`RasterTests` checks those rules on known pixels and that every chart in the goldens draws. Comparing with Windows would need the program's calls played through real GDI.

## 12. Open questions

What is left for future work. Each item links to where it is described; ❓ means the rule isn't known, 🟡 that a rule fits the evidence but hasn't been read from the program or tested widely.

**Layout**

None known.

**Drawing**

None known.

**Rendering**

- 🟡 Whether `ChartRaster`'s pixels are Windows's (§11): it follows GDI's documented rules, but nothing has been compared with real GDI output. That needs the program's calls played through GDI on Windows (the Windows Forms explorer, or a helper that replays the harness's recorded calls) to make bitmap goldens. Text will differ most: Windows hints TrueType glyphs at small sizes, and the rasteriser doesn't.

The file format's own open questions are in `Notes.md` §7.
