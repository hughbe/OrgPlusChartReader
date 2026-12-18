# The page

Where the laid-out chart sits on the page.

## The page comes from the printer

**The page size isn't taken from the file.** The orientation and paper size in [`0x0022`](../format/records/0x0022-page-setup.md) (offsets 4 and 32), and the paper fields of the [`0x0089`](../format/records/0x0089-dev-mode.md) DEVMODE, make no difference to the layout: every value of each gives the same picture.

The program lays the chart out on the page its printer gives it. The harness's printer gives a Letter page in portrait, **1224 × 1584** view units, and the samples were laid out on that page.

A renderer takes the page size as an input.

**Margins** are `0x0022` offsets 12–27: left, right, top, bottom. The printer edge allowance (offset 28) moves the chart only when it is centred across more than one page ([below](#centred)).

## Across the page

### Centred

With **centre horizontally** set (`0x0022` offset 10, as in every sample), the chart is centred between the left and right margins. The anchor x is ignored.

What is centred is the chart's **outline**: how far the outline the program packs subtrees with reaches, at any height. In it:

- a box counts as its rectangle ± its whole border (outer + gap + inner), with the room its shadow reserves;
- a stack's frame below a box counts as a box's border would, ⌊*o*/2⌋ − 1 beyond its reach, with *o* its first box's outer width. A top-level stack's frame doesn't, and nor does a style 28 frame;
- lines, and the space kept beyond them, count as [columns](columns.md#how-far-a-line-reaches) describes, one unit further than the reach these pages pack with.
- a silent position in an ordinary group counts from a unit right of its line ([silent positions](rows.md#silent-positions));
- a top-level text list (style 5) starts at its line, where a parent's stem would be. When nothing reaches left of the line's x, not even the line's own left half, the outline of a list of one box starts a unit right of the line whatever its pen, unless that box [encloses](lists-and-stacks.md#enclosed-stack-style-19) a group, when it starts at the line. That centres the chart as an outline from the line one unit wider on the right would, but counts a unit narrower each side towards the pages it needs ([a chart wider than the page](#centred)). A list of more than one box counts its line's left half, ⌊pen/2⌋: when nothing reaches further left than that, the outline starts there and counts one unit further right;
- a hairline frame round stacked boxes reaches one unit further right where a column, not a box, reaches furthest, and starts a unit past its left line when the stack's width is even ([stacks](lists-and-stacks.md#exceptions)).
- a style 9 frame counts *near* clear of its left line, and a hairline listed frame a unit further right where a subtree reaches past its box ([listed stacks](lists-and-stacks.md#listed-stacks-styles-7-and-9)).

With the usual borders the outline is the [reach](reach.md) and one unit more each side. That centres the chart in the same place. It differs where one side of the chart is a box whose outer width *o* isn't 2 or 3 and the other side isn't: a box then counts ⌊*o*/2⌋ − 1 beyond its reach, one unit less without a border and one more with a 4-wide line.

**A chart wider than the page** is centred across as many pages as it needs. Pages side by side overlap by twice the printer edge allowance *A*, so *n* pages of width *W* span *S*(*n*) = *n* × *W* − 2*A* × (*n* − 1). With *L* and *R* the margins, *E* the width of the chart's outline and *n* the fewest pages with *L* + *E* + *R* ≤ *S*(*n*):

> outline's left = ⌊(*L* + *S*(*n*) − *R* − *E*) / 2⌋

So it is centred between the left margin and *n* pages less the right margin. The title is wrapped to *S*(*n*) less both margins. A box whose outline is 56 wide (a 54-wide rectangle with the usual border) needs two pages when the margins leave 57 between them, and one when they leave 58.

In the table, the widths and left edges are of the reach, one unit inside the outline:

| Chart | Left edge |
|---|---|
| a single box 113 wide | 555 (the rounding is downwards: not 556) |
| 1381 wide on a 1224 page (two pages) | 533 |
| 2788 wide (three pages) | −782 + 1224 |
| a row 1943 wide with margins of 200 and 100 | 302 |
| 1100 wide with margins of 72 | two pages, though it would fit one without its margins |

### Not centred

With centre horizontally clear, the top-level boxes' **stem** is at the anchor x (`0x0022` offset 36). The stem is a single top box's centre, or where a parent of several top boxes would stand. The anchor is a position on the page: the margins aren't added.

But the chart is then kept on the page:

1. its reach is kept one inside the first page's right margin;
2. then one inside the left margin, which wins.

The chart is printed on as many pages as its reach then needs, and the title is centred across them.

### The saved anchor

The program saves the anchor x it ended up with: the stem's x on the page, centred or not. For top-level boxes in a column hung from a parent (styles 12 and 22), the stem is the middle of the first box's [reach](reach.md#the-room-a-shadow-reserves): its centre, moved by half the difference between the room its shadow keeps on its right and on its left, rounded down. A drop shadow 8 right moves it 4 right, one 12 left 6 left. For a top-level stack (style 6, which is how the program saves a top-level style 19), it is where a parent would stand: over the middle of the frame and the frame's shadow ([stacks](lists-and-stacks.md#across)). A top-level style 7 or 9 stack's stem is where its line would be.

That is why a left or right shadow moves the stored anchor in the samples. The shadow's room changes the chart's reach, and so where the centred chart's stem falls.

## Down the page

### Not centred

The **anchor y** (`0x0022` offset 40) is a position on the page, measured from the top of the page. The top margin isn't added.

But the chart never starts above the title's block:

> top = max(anchor y, top margin + 4 + the title's lines × (cell height + 2 + its text shadow's height) + 4)

The title is [part 1 of the chart title](../format/records/0x0026-title-part-index.md), in its own font. A [text shadow](text.md#text-shadows) on it adds the room it takes above and below to each line. Its lines are separated by carriage returns and then [wrapped to the pages' width](drawing.md#the-title), and an empty title still takes one line.

So a chart with a one-line 14 point title can't start above 41 below the top margin, and a second title line moves that down by 33. The samples' anchor of 41 is exactly that limit.

The top-level boxes then start as if they hung from a joining line at that top:

> drawn top of a top-level box = top + `0x0054` offset 10 + the root group's `0x0042` offset 6 + `0x0054` offset 12 + *o*/2 + its shadow's room above it

With the defaults (22, 0, 22, *o* = 2) a chart at the limit starts at 86.

### Centred

With **centre vertically** set (`0x0022` offset 8), the chart is placed midway between the bottom of the title's block and the page height less the bottom margin. The anchor y is ignored.

It is placed as if it started *a* above its top boxes' outlines, with

> *a* = `0x0054` offset 10 + the root group's drop + offset 12 − 5

which is 39 with the defaults. With *T* the title block's bottom, *B* the bottom margin, *H* the page height and *h* the chart's height from its top outlines to its lowest reach, the top boxes' outlines are at

> ⌈(*T* + *H* − *B* + *a* − *h*) / 2⌉

### The saved anchor y

The program stores an anchor y for a centred chart only when it [converts](../format/versions.md#opening-a-chart-from-another-edition) a chart from another edition, which clears centre vertically: the stored anchor keeps the chart about where centring put it. It measures the chart's height *h*′ from its top boxes' tops to its lowest box's bottom, each box with its whole border (outer + gap + inner) and its shadow's room on that side; a box with no border counts neither. Then

> anchor y = *T* + (*H* − *B* − 4 − *T* − (*h*′ + *a* + 5)) / 2, the division rounding towards 0

with *T*, *H*, *B* and *a* as above.

## How the pages are settled

The program settles the pages as the chart opens, after the layout: it counts the pages across and places the chart across them, lays the [title](drawing.md#the-other-parts) out on that span, which ends by counting the pages down and placing the chart down them, and then does all of that once more with the title as laid out. Each count works the same way along its direction:

- The margins are never less than the printer's unprintable strips.
- A page's **step** is the page less both strips and twice the edge allowance.
- The chart needs its outline and both margins; down the page, also the tallest part of the title's top row that overlaps the chart across, and the tallest of its bottom row.
- That fits one page, or two pages less their overlap (twice the page, less twice the edge allowance and both strips), or else two such pages and as many steps more as cover the rest.
- The count is made again only when the chart no longer fits the pages, the step has changed, or the chart would fit one page fewer.
- When the pages down change, the title's bottom row moves with their bottom.

The chart is then [centred](#centred) or [kept on the pages](#not-centred) as the sections above say.

## Fitting to pages

With fit to pages set ([`0x009B`](../format/records/0x009b-fit-to-pages.md)), each count first works out how small the chart must be printed to fit the pages asked for:

1. The margins are taken at the stored scale, when there is one.
2. The room is the pages across (or down) asked for, less the overlaps between them, less both margins. Down the pages, the title's rows also take their room.
3. The scale is the smaller of the room across over the outline's width + 36 and the room down over its height + 36.
4. At 1 or more, or 0, the chart is printed at its own size and the stored scale is 0. Otherwise the page, the printer's strips and the edge allowance are enlarged by the inverse of the scale for the count, the margins are enlarged with them, and the scale is stored in thousandths, rounded down.
5. The margins are kept, rounded half up.

So the pages are counted as if they were larger, and the chart is printed smaller to fill them. `MarginsTwoPages`, two pages wide, fitted to one page puts its stem at 812 instead of 1274.

## A chart from another edition

A chart from [another edition](../format/versions.md#opening-a-chart-from-another-edition) is converted after its pages are settled, so its pages are settled for the chart as it was. The conversion turns fitting to pages off, and the program then lays out the converted chart and runs one more cycle: the pages across, then the title, which counts the pages down and keeps the shapes on them. That cycle starts from the pages the open left. A fitted chart keeps the enlarged margins and the stored scale, but the span and the step go back to the page's own, so the chart is placed at its own size between margins that were enlarged for a smaller one.

OrgPlus 4's `Acme Computers.opx` is fitted to one page as it opens, at a scale of 615, with margins of 111 across and 99 down. Converted, it is placed at its own size between those margins on a span of 2420 by 1584, two pages across.

## What is printed

The metafile holds what is in the area the host asks for.

- The program leaves out a box whose outline starts outside the area, and its text, and a group's lines when they start outside it.
- A larger area takes in more of the chart without moving it. An area of many pages gives the whole chart.
- An area whose corner isn't at 0, 0 moves the picture by that much.

So with the first page as the area, which lines beyond its right edge are printed depends on where each group's lines start.

The program refuses a chart larger than about 20 × 15 inches ([maximum chart size](../format/reading.md#maximum-chart-size)).

## Evidence

- **The passes:** the open calls `0x41A77F`, which sets the document's outline (`+0x4E`, `+0x52`) and stem (`+0x76`) and calls the pagination across (`0x4D23C0` with its second argument 0) and the title layout (`0x4D3558`), which ends with the pagination down (second argument 1); then `0x4D440A` runs the pagination across and the title layout again. The anchor is the document's `+0x6E` and `+0x72`, the span `+0x56` and `+0x5A` (5000 at first, from `0x48BA35`), the step `+0x5E` and `+0x62`, the margins `+0x7A` to `+0x86`, the strips `+0x8A` to `+0x96`, the counts `+0x9A` and `+0x9E` (10 at first) and the edge allowance `+0xA2`. The C# `Pages` ports them and gives the walk's anchor for all 848 program-written samples (`GroupPicture_MatchesTheProgram`), the 13,858 corpus charts (`CorpusGroups_MatchTheProgram`) and 292 charts of random text (`PaintedTests`).
- **Fitting to pages:** the start of `0x4D23C0` (`0x4D2531` to `0x4D2D45`) when the document's `+0x2A` has flag 4; the constants are 1000.0 (`0x530130`), 1.0 (`0x530138`), 0.0 (`0x530140`) and 0.5 (`0x530148`). Measured on five charts, each fitted to one, two and three pages across and down with stored scales of 0, 500 and 750 (`PaintedTests`, `test_fitting_to_pages_scales_the_margins_with_the_chart`).

- **A chart from another edition:** a probe of the open of `Acme Computers.opx` logged the page routines in order: `0x41A77F` (the pagination across, then `0x4D3558`), `0x4D440A`, the conversion `0x49A311`, then `0x41A77F` once more, which started from span 1989 by 2574, anchor 1000, 224, margins 111, 94, 99 and 99 and scale 615 and ended with span 2420 by 1584 and anchor x 1215. The C# layout gives the same, and the program's printed picture (`Edition/FitToPages`, `Edition/FitToPagesShape`; `LayoutTests`).
- **Pages that overlap:** Org Plus for Windows 3.0's `Samples/OrgPlus3/TUTOR1.OPX` and `TUTOR2.OPX`, landscape with margins of 72 and a printer edge allowance of 7, are wider than a page: the program centres them across pages that overlap by 14 and wraps their titles to that span, and the C# layout draws both as it does.
- **The title's text shadow:** `Samples/OrgPlus3/SAMPLE2.OPX` has a title with a text shadow; its chart starts that much lower on each title line.
- **The saved anchor y:** the pagination (`0x4D34C8`) runs as the chart opens, before the conversion (`0x49A311`) clears centre vertically, and writes the anchor y the conversion keeps. Measured on charts marked as another edition's and centred vertically: borders 0, 1, 2, 12 and 22 each with shadow types 0 to 9 (55 charts), the edge allowance, a line shadow, rounded boxes, styles 2 and 3 and a title text shadow (7 more), and a wider gap, a 300-wide box and four boxes in style 2 (4 more): the formula gives every anchor the program saved, as it does for `SAMPLE2.OPX`.
- **A top-level text list of one box enclosing a stack** (styles 19 and 33) under borders 0, 1 and 12 is centred half a unit further left than a list of one box without: the enclosed box at 606 under border 12 (`th18_5_19_` cases, 12 charts, and `tg_TopToTop_5_19`). The sample is `Generated/Style/TopTextListOverEnclosure`.
- **A top-level text list of one box on a narrow page:** a list of one box over a style 9 stack of one, no border, centred on pages 1,224 − *U* wide (`th21_5_9_d_b0` cases, 36 charts): its outline from the line runs 80 with the unit right, a column's 79, yet the program fits it on one page from *U* 80, the column from 81, so it counts 78 towards the pages. `Generated/Style/TopTextListOnANarrowPage` fits on one page, its title wrapped and the stacked box at 46, 294.
- **A top-level text list of several boxes:** three top-level list boxes over hung columns (styles 12, 22, 2 and 16) and other styles under eight borders and three pens (`th2_` and `th3_` cases, 531 charts, of which 61 would be a unit off otherwise): the outline starts at the line's left half. `Generated/Style/TopTextListOverHungColumns` puts the line at 498.
- **A top-level text list:** charts whose top-level group is a text list, with text lists, columns, mirrored text lists and staggered rows below (`cr_os_5_`, `s5_`, `s18_` and `v1_s5_` cases, 71 charts): the chart is centred a unit left of an outline starting at the line exactly when nothing reaches left of the line, as in `Generated/Style/TopTextListOverColumn`. A line 1 wide counts from a unit right of its x, but the chart is centred as with a line 2 wide: `Generated/Style/Style22` and `TopTextListThinLine` put the line at 489, as do the 27 `cr_tl_` charts, nine samples with lines 1, 4 and 8 wide. A line 4 wide reaches left of its x, and the chart is centred on its outline as it is.

- The outline: pagination (`0x4D23C0`) centres at `0x4D2F8C`, halving the space left by the width at `[obj+0]` and adding `[obj+0x28]`, how far the outline reaches left of the chart's origin. `0x41A77F` fills those from a rectangle at offset `0x1C` of the chart's block, which `0x436BF7` sets (`SetRect` at `0x436D83`) from the root's left and right contours.
- The outline's reach was compared, side by side, with the layout's on 2,685 charts: chains of styles 2, 12, 16 and 22 with pens of 1 to 8, random trees, and borders and shapes. A single box under borders 0, 1, `0x0A`, `0x0C`, `0x0E`, `0x16` and `0x1F` reaches its rectangle ± 0, 2, 1, 4, 8, 8 and 8.
- The page count: a box with a 56-wide outline between margins leaving 56, 57, 58 and 59 is centred across two, two, one and one pages. Dividing by the space between the margins gives the same there, but not for charts several times wider than that space: in `li_Generated_Layout_MarginsTwoPages_3` a row 2060 wide with margins of 200 and 100 is centred across two pages (its first box at 244), and in `li_Generated_Layout_TitleWrappedInWords_2` a box 134 wide with margins of 583 across two (at 1157); the 1943-wide row in the table is placed for two pages too.
- Centring across pages: `Samples/Generated/Layout/MarginsTwoPages` is the 1943-wide row.
- Not centred: measured with a single top box and with `Connectors/Co6` (three top boxes over a subordinate with assistants), with margins of 0 to 400 and anchors of 200 to 900.
- The saved anchor holds for every program-written chart the layout covers (`GeneratedSampleTests`). The top-level stack: 38 charts of stacks of one to three boxes with shadows of each direction and depth, saved through the program, and `Generated/Style/OrgPlus19Shadow`. The hung top-level stem: `Generated/Style/OrgPlus12` and `OrgPlus22` save 646 and 579, their single top box's centre. With a drop shadow on that box, `OrgPlus12UnderDropShadowRight` and `OrgPlus22UnderDropShadowRight` (8 right) save 4 right of its centre, and the `Left` samples (12 left) 6 left of it.
- Centre vertically: `Samples/Generated/Layout/CentreVertically` and `CentreVerticallyMargins`. Measured with charts one to four levels deep, titles of one to three lines, top and bottom margins of 100, different gaps and a group drop.
- What is printed: `StyledTrees/Styled06` is three pages wide. With the first page as the area the program prints 7 boxes, and with four pages all 27, at the same positions.
