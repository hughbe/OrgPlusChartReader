# Editing a chart

How the 1995 build changes a chart when it is edited with its tools, menus and mouse, and what it then saves. The C# library makes the same changes ([the C# library](library.md#editing-a-chart)), and its save writes the bytes the program would.

The program holds a chart as groups of box entries ([structure](format/structure.md)). Each edit changes those groups in memory and lays out again only what it marked. The save writes the groups as they stand. So a chart edited and saved can differ from the same chart written afresh and opened: a box keeps the size it was last measured at, and the table of shared sizes keeps the sizes the boxes left in it.

## Laying out after an edit

After each edit the program:

1. measures the boxes the edit marked as unsized, and the boxes whose level's shared size changed ([box size](rendering/box-size.md#shared-sizes));
2. lays out the groups the edit marked as stale ([layout](rendering/README.md));
3. works out the pages again.

An edit marks the group it changed and every group above it as stale, and marks each entry those groups hang from as having boxes below it to measure.

Edit > Clear does more. It empties the first level of the shared-size table, adds every box to the table again from the top, and measures every box.

## A new chart

File > New opens `C:\ORGCHART\Template.MSO`, the template the installer copies, and saving the new chart gives what opening and saving that template gives. When the file is missing, the program builds a chart of one box instead. The box uses template 1, which shows only the Name field, and is 180 by 36 view units. `OrganizationChart.New()` returns the file the program saves for that one-box chart.

A new chart's window starts with the box's text open for typing. The new chart was never opened, so its save leaves out what the open does to a file: the field definitions keep the kinds the program gave them, where the open would make the first text field a Name field. The program holds each of the new chart's templates only while a box uses it, and the save leaves out the ones no box uses, other than template 0. Typing a title into the box gives it template 3, and template 1 goes.

## The box tools

The Subordinate, Co-worker (left and right), Manager and Assistant tools each add one box next to the box clicked. The new box:

- copies the clicked box's border, shadow, fill, border colour, shape and template, and the clicked group's lines and gaps;
- has empty text in every field;
- is the size the preferences give a new box (180 by 36 unless changed), or, when the tool goes into an existing group, the size of the box it goes beside;
- is selected alone and becomes the current box.

Where the box goes:

- **Subordinate**: last in the group below the clicked box. Assistants and groups whose silent positions may stand anywhere are passed over: the box goes into the first group below them that has neither, or into a new group below the last silent position when none hangs there. A clicked box with no group below gets a new group of the chart's default style. Below a co-manager the box goes below the group's silent position.
- **Co-worker**: before or after the clicked box in its group.
- **Assistant**: after the last assistant of the clicked box, or into a new group of the default assistant style, which ends in a silent position. What hung below the clicked box then hangs below that silent position.
- **Manager**: the new box takes the clicked box's place, and the clicked box goes into a new group below it, keeping what hung below it. On a co-manager, or on the only assistant, the new box goes above the whole group. The new box's place is counted in its level again as unmeasured, so a level the clicked box had set is worked out again, and the place is marked as having boxes below it to measure, so the clicked box is measured in the same pass as the new box.

A new group takes the chart's default group style and its stem parameter (`0x0FFD` offsets 14 and 16). Styles above 28 become style 0.

## Deleting boxes

Edit > Clear takes the selected boxes out, one group at a time from the top. What hung below a box taken out moves up into its place. Groups emptied go, and groups left with one box stop having silent positions anywhere. Co-managers left with one box stop being co-managers: the group gets style 0 and loses its silent position, and what hung below the silent position hangs below the remaining box.

When the selection is every box, the chart keeps its top box, with the text of every field emptied, and that box becomes the current box.

## Typing a box's text

Typing into a selected box opens its text for editing and replaces its first field; Tab moves to the next field. The new text takes the format of the field's first character, so the styles that began at later characters are dropped. Opening the text takes the selection away and leaves the current box's group unset (`0x0FFD` writes -1). When the editing ends the box is measured again.

When the chart laid out after the typing would be larger than 22 by 17 inches, the program refuses the text: it says so and puts the box's old text back, and the box stays selected.

## Box styles

The Boxes menu changes the boxes selected:

| Command | What it sets |
|---|---|
| Border Style (1500–1582) | The border's style and the widths of its lines. The command id is 1500 + the outer width + 10 × the inner width. |
| Shadow (1601–1608) | The shadow's type and offsets. The colours are kept. |
| Border Line Style (2101–2103) | The border's pattern: solid, dotted, dashed. |
| Box Color (511) | The fill. The dialog's default swatch means the default fill, which isn't painted. |
| Border Color (513) | The border's colour. |

A border or shadow command changes the box's size by the change in the room its border and shadow take; a colour command doesn't change its size. The library measures the box again after each, which gives the same size.

Border Style's None keeps the widths of a single line (2, 0, 0) and marks the box as having no border. A shadow, border line style or border colour on such a box gives it a single line again, with those widths. A shadow then sets the pen to Single1; a border line style or border colour sets the widths and pen of Single1 together.

The style of the box's group decides where these commands act:

| Group style (file) | Where Border Style, Shadow, Border Line Style and Border Color act |
|---|---|
| 6, 7, 9, 28 (the stacks, whose boxes share a frame) | On the frame, the group's first entry, once for the group, whichever of its boxes are selected. Border Color also gives the frame a single line. |
| 5, 18, 19, 33 (text lists and the styles whose boxes have no outline) | Nowhere. The command changes nothing. |
| Every other style | On each selected box. |

Box Color acts on each selected box in every style.

With the group selected (Select > Group), a Boxes command acts on each of its boxes. A group style rebuilds the group's lines unselected, so a Boxes command straight after it leaves them so. `Box.SetGroupBorder`, `SetGroupShadow`, `SetGroupBorderLine`, `SetGroupFill` and `SetGroupBorderColor` make these commands; on a group the previous group command left selected they keep the selection as it is.

## Group styles

The Styles menu styles each group whose boxes are selected. Its commands are 300 + the internal style ([layout styles](format/layout-styles.md)). The program builds the menu's items from pictures when it starts, and disables seven of the fifteen for good: 307, 310, 311, 317, 320, 321 and 331. The library's `GroupStyle` offers the other eight. Select > Group first selects every box of the clicked box's group, leaving out its silent positions, and every line of the group. It unsets the current box's group and keeps its place.

A group style:

- sets the group's style, clears its stem offset and its parent placement, and for styles 23, 25 and 29 its gap above the line, or for 24, 26 and 32 its stem above the row;
- clears each box's space before it and the value at `0x0051` offset 24;
- for a text list (13) aligns every field of every box left, and for style 18 right;
- keeps the stack gap only for styles 4, 9, 13, 14, 18, 19, 28 and 33;
- gives the group's lines after the first the first line's settings;
- makes the box above enclose the group for styles 19 and 28, and hang a chain for styles 24, 26 and 32.

The menu refuses a style under 23, and co-managers, for an assistant ("You cannot change the style of an assistant position"). It then sets the chart's default style for new groups instead (`0x0FFD` offset 14, or offset 18 for the styles 23 to 33), as it does whenever a command styles nothing.

A group below a silent position of a group whose silent positions may stand anywhere is styled from that group. The group with those silent positions is never styled itself. In the charts the program makes, such a group holds only silent positions, because co-managers and Paste make it that way. A chart whose records put boxes beside them keeps those boxes' style: a group style selects their group and changes nothing, and co-managers are refused with "Co-managers must have the same manager and be adjacent within their own group" and become the default style for new groups. The Text menu doesn't change those boxes either, while the Boxes and Lines menus do.

**The assistants' style (325)** makes a group a group of assistants. The group gets a silent position last if it has none, and co-managers stop being co-managers first. The box above is flagged so that, when the menu reaches its group, the two groups of assistants join, and a group above with silent positions anywhere joins its groups. The menu reaches the groups above after the group selected. A group already of the style is left alone.

The silent position this adds takes its size from memory the program never sets (see Evidence). The C# library saves 0 there.

**A style on some boxes of a group.** With only some of a group's boxes selected, in one run, a group style splits the group round them first. The boxes before the run, the run and the boxes after it each go into a copy of the group, and each copy hangs below a silent position of the group, which becomes a group with silent positions anywhere and of style 0. The run's copy then takes the style. The assistants' style keeps the selected boxes in the group instead: the other boxes go into a copy of the group, which hangs below the silent position the group gets last, and the group becomes a group of assistants. Selected boxes that aren't in one run are refused.

## Co-managers

Styles > Co-managers (334) gives the group a silent position last if it has none. The groups below its boxes are taken off them and gathered into one group, which hangs below that silent position:

- the first group is kept as it is;
- when a second one comes, the gathered group becomes a group with silent positions anywhere: its boxes go into a copy of it, which hangs below a silent position, and the new group hangs below a second;
- each later group hangs below a silent position of its own, and a group that already has silent positions anywhere gives the gathered group its entries;
- groups of assistants merge instead.

When any box of the group has its branch hidden, the program refuses with "You cannot perform this operation on a hidden branch" and leaves the group as it was. It doesn't set the default style for new groups, but the group's last selected box becomes the current box. Making co-managers has its own refusal for groups below that are some shown and some hidden, but this refusal comes first, so it is never reached.

## Selecting

A press with the selection tool on a box that isn't selected selects it. A press on a box that is already selected depends on where it lands. Inside the box's text area, which is the box less the room its border and shadow take and 2 more, the press marks the box for its text to be edited, and moving the mouse with the button down drags a selection rectangle instead of the box. On the border the press starts a move ([moving a box](#moving-a-box)). A click on an empty part of the page deselects every box, line and drawing object, and the current box stays. A click on a box also deselects the lines Select > Group selected. `OrganizationChart.Deselect` does the same.

🟡 The selection rectangle selects the boxes and lines it crosses.

## Moving a box

Dragging a box with the selection tool and dropping it on another moves the box, with everything below it. The mouse's press selects the box alone and makes it the current box. The move keeps both: the selection goes with the box, and the current box stays at the place the box left.

Where the button is let go on the target decides the drop zone. In the top two thirds of the target, its left half drops the box before the target and its right half after it. In the bottom third the box goes below the target. Three cases change the zone so that the drop isn't a no-op:

- Dropping on the left half of the box's own right-hand neighbour puts the box after it.
- Dropping on the right half of its own left-hand neighbour puts the box before it.
- Dropping below the box's own manager puts it after the manager.

A box can't be dropped on itself, on a selected box, or on a box below it. The program then says how to move a box and nothing moves, but the box stays selected.

**Before or after.** Within its own group the box changes places. Otherwise it goes into the target's group, and when that group is co-managers the group is made co-managers again ([co-managers](#co-managers)).

**Below.** On a target with boxes below it, the box goes last among them, before any silent position. Below a group of assistants the box goes into the group below their silent position. An assistant instead joins the assistants. A box that isn't an assistant, with nothing below the silent position, goes into a new group there. On a target with nothing below, the box goes into a new group below it. The new group copies the box's old group. When the box was an assistant or a co-manager, the new group gets a silent position after it.

**The group the box left.** A group left empty goes. When it hung below a silent position of a group whose silent positions may stand anywhere, that silent position goes too, and a group left with one entry stops having them. Co-managers left with one box stop being co-managers. A group of assistants left with only its silent position goes, and what hung below that silent position hangs from the box above.

The shared sizes the box's old and new groups set are worked out again.

## Copy, Cut and Paste

Edit > Copy keeps a copy of the selected boxes in a store of its own: the box alone, the box and everything below it after Select > Branch, or every box of its group after Select > Group. Select > Branch on a co-manager takes every co-manager and the boxes below them. Each copied box keeps its records and the sizes it was last measured at. When every box of the chart is selected, as after Select > All, Copy instead copies the whole chart as it stands, with its selection. A chart of one box counts as every box selected. Edit > Cut copies the selection as Copy does, never as the whole chart, and then clears it as Edit > Clear does ([deleting boxes](#deleting-boxes)).

Paste acts on the box selected alone:

- When the store holds one box and the selected box shows no text and no label, such as a box a tool has just made, the selected box takes the copied box's records. No box is added.
- Otherwise the copied boxes go below the selected box, or below the co-managers' silent position when the selected box is a co-manager. With nothing below that place they hang there in new groups, which take the copied groups' styles, lines and gaps. With a group below it, that group is taken off, the copied boxes join it as the program joins groups, last among its boxes or below the last silent position of a group of assistants, and the result hangs there again. When one of the two groups lets silent positions stand anywhere and the other doesn't, the paste adds a silent position: at the end of the group below when that group lets them stand anywhere, with the copied boxes below it, and otherwise at the start of the copied group, with the group below hanging below it.
- Each paste of the second kind adds a copy of template 0 under the next free id. No box uses it.

The pasted boxes are counted in their levels' shared sizes with the sizes they were copied at, and are then measured again. A pasted silent position keeps the copied one's sizes. A paste of the whole chart leaves the pasted boxes and lines selected, as they were when copied, but the window still counts the one box selected, and the save writes that count. The box pasted on is the current box.

A paste that would make the chart larger than 22 by 17 inches is refused with the message "Your chart cannot exceed the MS Organization Chart size limit (22 x 17 inches)". The chart stays as it was before the paste, with the box pasted on selected and current. The library finds this when the chart is saved, as it does for typing, and puts the chart's records back as they were before the paste. It can do that only when no edit other than Copy or a deselecting click follows the paste, and otherwise the save throws `NotSupportedException`. Edits after it act on the chart as it was before the paste.

## Text styles

The Text menu changes the text of the boxes selected:

| Command | What it sets |
|---|---|
| Font (401) | The face, size and style the Font dialog returns. |
| Color (404) | The text's colour. The dialog's default swatch changes nothing. |
| Left, Right, Center (407, 408, 409) | The alignment, saved as 0, 2 and 1. |

The Font dialog opens with what the selected text has in common. When the runs differ in face, size or style, the program leaves that part blank (`CF_NOFACESEL`, `CF_NOSIZESEL` or `CF_NOSTYLESEL`). A part left blank is kept as each run had it, and a part chosen is set on every run.

Each command measures the boxes again.

## Line styles

The Lines menu changes the lines selected. Select > Group selects the lines of the selected boxes' groups, and Select > Connecting Lines (1109) selects every group's lines and no box.

| Command | What it sets |
|---|---|
| Thickness (1700–1706) | The group's line thickness, the command id less 1700, and shows the lines again if None had hidden them. |
| None | Hides the lines. The thickness is kept. |
| Style (1801–1803) | The pattern: solid, dotted, dashed. It shows the lines again. |
| Color (512) | The colour of the group's lines. |

Select > Connecting Lines leaves the current box's group unset (`0x0FFD` writes -1) and keeps its place.

## The chart's colour

Chart > Background Color (611) sets the chart's background colour (`0x0020` offset 16). The default swatch gives the default colour, which saves the window's colour with the flag at offset 19 set and the high byte at offset 32 `0xFF`.

## Colour palettes

A chart with a colour palette ([`0x0090`](format/records/0x0090-color-palette.md)) lists the palette's colours first in the Color dialog, nine to a row, and the standard colours after them. The save then writes the colour of every text run and every line, where without a palette it writes only those that differ from the defaults.

## Drawing tools

The drawing tools add a shape after the others and select it alone. Boxes stay selected. A shape drawn keeps the rectangle the tool gave it: the open's rule that keeps shapes on the page ([shapes](rendering/shapes.md#kept-on-the-page)) runs only when a chart is opened.

| Tool | Shape | Made from the drag |
|---|---|---|
| Straight line (3009) | Horizontal or vertical line | Horizontal when the drag is at least as wide as it is tall, vertical otherwise. The line keeps the start's row or column and runs to the end's column or row. It is made only when it is at least 10 long. |
| Diagonal line (3010) | Free line | From corner to corner. A line under 10 one way is made 10 that way, by moving its right or bottom end; under 10 both ways it isn't made. It rises left to right when the drag started at the top right or bottom left. |
| Rectangle (3012) | Rectangle | From corner to corner, when it is at least 10 each way. |
| Text (3002) | Text box | See [text boxes](#text-boxes). |

A line is 2 thick, centred on the start's row or column, solid and black, whatever the chart's own line. A rectangle has a single black border, no shadow and the default fill. With a colour palette whose third entry isn't a default colour, a line takes that colour, a rectangle is filled with it, and a rectangle's border takes the seventh entry.

A drag starts only inside the page's margins, and the program keeps the mouse inside them, scrolling the window as it goes. The library takes the two points as given.

## Text boxes

A click with the text tool deselects every box and opens a text control at the point. The current box stays. When the typing ends, the text box is made from the control:

- its left edge is 4 left of the point, and its top edge half a line and 4 above it;
- it is 8 wider than its widest line and 8 taller than its lines, a line being the font's height and 2;
- it has no border, no shadow and the default fill, and its text is aligned left and not wrapped;
- with a colour palette whose third entry isn't a default colour, its border takes the seventh entry and its text the first.

Nothing typed makes no text box, but where the control opened the click still deselects the drawing objects. The tool makes a text box only at a point inside the page's margins and at least 72 inside the right and bottom ones. A click on a box or the title edits that box's text instead, and a click elsewhere while a text box is being typed only ends the typing.

## Connectors

The connector tool runs a [connector](format/records/0x0055-connector.md) from a side of one box to a side of another. The button's press picks the first box and side, and its release the second. The program refuses a connector from a box to itself, and a fifth connector on either box, with the message "Drag FROM the edge of one box TO the edge of another box…".

The press on a box deselects every drawing object, even when the connector is then refused. The new connector is selected alone, as a drawn shape is. A click on a box with the selection tool or a box tool also deselects the drawing objects, but choosing a tool doesn't.

The program routes the connector as it paints the chart, and routing sets its offsets ([connectors](rendering/connectors.md#routing-sets-the-offsets)). It routes every connector again after each edit, first with only the start box where it now is, and then cuts the offsets of any route that runs off the pages ([routing after an edit](rendering/connectors.md#routing-after-an-edit)). An edit that moves boxes can therefore change the offsets of connectors already in the chart.

The save writes a connector's line and line shadow only where they differ from the chart's defaults, as it does for a group's lines, and the line always when the chart has a colour palette. A line style command that makes the chart's lines dotted therefore drops a drawn connector's dotted line record.

Clear takes out the connectors of each box it takes out, with their line and arrowhead records.

## Hiding boxes and branches

The 1995 build has no command that hides or shows a box or branch. The routines that do it, `_PGShowPos` and `_PGShowBr`, are exported for another program to call, but nothing in the program calls them. A hidden box therefore comes only from a file.

## Versions

Everything here is about the 1995 build. Org Plus has its own editing commands, which haven't been run.

## Evidence

**Routines.** Each is listed in [the program's routines](reverse-engineering/program.md#editing).

- The box tools: `0x4140DD` takes the click and `0x41179E` makes the box. A tool then runs `0x43F494` (sizing), `0x4375BE` (layout) and `0x41A77F` (pages). `0x4381F6` marks the groups stale up the tree.
- Edit > Clear (command 211): `0x40D3EA`, which takes boxes out with `0x40C548` and joins groups with `0x408ED3`. Clearing every box: `0x4AEB3A`.
- Typing: the first `WM_CHAR` goes to `0x49E2D9`, then `0x4C8E27`. The refusal goes through `0x48141B`, `0x4811B3` and `0x4AE776` (string 21).
- The Styles menu's items: `0x4C1620` turns each into an owner-drawn picture with `ModifyMenuA`, and a fixed list in it adds `MF_DISABLED` for the items at positions 0, 3, 4, 5, 8, 9 and 10. No code enables them again.
- The Styles menu: `0x41B63B`, which walks the groups with `0x401000`. The walk visits a group after the groups below it and calls `_PGGroup` (`0x401D24`) or, for 325 and 331, `_PGAsst` (`0x40578C`). Both style a group with `_PGSetBranchID` (`0x405C9F`). `0x41CA83` refuses styles for assistants (message `0x1C`), and `0x41C995` sets the default. Select > Group is `CHF_SelMsgL` (`0x43A4CA`) with message `0x452`. Text alignment: `0x4DA77C`.
- The assistants' style: `0x417E0C` adds the silent position with `0x426DD1`, passing a rectangle on its stack that it never sets. In the harness the size saved is a heap address subtracted from a stack address, for example 63316 by 1060 in `Tree00/Style/Style28`. The harness records these sizes (`silent_sizes` in its cases), and the test puts them in place of the 0 the library saves before comparing.
- A style on one box: `_PGGroup` calls `0x417636(group, first, end, count)` for a run of selected boxes that isn't the whole group, and `_PGAsst` calls `0x417E0C` with its third argument 0, which copies the group and takes the selected runs out of the copy and the other runs out of the group with `0x417C0F` and `0x4294D2`. `Tree00/StyleBox/*` styles B02, B04 and B06 (the first, a middle and the last of a group of five) alone with each style: B04 and a column (306) saves G1 as three silent positions with B02 and B03, B04, and B05 and B06 below them; B04 and the assistants' style (325) saves G1 as B04 and a silent position, with B02, B03, B05 and B06 below it.
- The Manager tool's sizing: on B03 of `Anywhere.opx` the first pass of `0x43F494` shares the new box's width (180) and then B03's (67) through `0x44050A` before `0x43F098` works the level out again, and level 1 starts that pass at 0 marked as shrunk. On B04 of `Lots.opx`, where B04 had set level 1 at 154, level 1 also starts at 0 marked as shrunk, and working it out again widens level 0 to 180. Before this was ported, the library measured B03 a pass later, after B03 had briefly set the level, so B02 and B04 kept 67 and the page's left edge came out 611 instead of 612 (`test_the_manager_tool_measures_the_box_below_the_new_box_in_the_same_pass`).
- Edits after a paste refused as too large: `Tree05/Clipboard/TooBig*` pastes a copy of the whole chart on B01, which the program refuses, then pastes again, uses the Subordinate tool, types, sets a border or copies and pastes a box. Each saves as the same edit on the chart as it was.
- A hidden branch: `_PGSetBranchID` (`0x405C9F`) returns error `0x6E` for co-managers when any entry has flag `0x10` (its branch hidden), after clearing each entry's `+0x58` and `+0x5C` and before it calls `0x4194DC`. `0x4194DC` returns the same error for groups below that are some shown and some hidden, which therefore never happens. `Samples/Editing/HiddenBranch.opx` is `Tree00.opx` with B04's branch hidden (`0x0051` offset 8), made by the program: Select > Group on B02 and Styles > Co-managers shows the message and saves the group unchanged, with `0x0FFD`'s default style unchanged and the current box at group 1, place 4 (B06). The other group styles on it style the group as usual.
- What a group style clears: `_PGSetBranchID` sets each entry's `+0x58` (the space before it, `0x0051` offset 20) and `+0x5C` (`0x0051` offset 24) to 0, and nothing in the program reads `+0x5C`. `Samples/Editing/Spaced.opx` is `Tree00.opx` with 40 before B04 and values at offset 24 of B04 and B05, made by the program: a group style on B02's group saves 0 in all three.
- Co-managers: `0x4194DC` gathers the groups with `0x419774`, which splits a group with `0x417636`, adds a silent position with a group below it with `0x4289B6`, and merges groups of assistants with `0x4191F5`.
- Box styles: the commands go through `0x406917`, which calls `_PGSetBorder` (`0x40179D`), `_PGSetShadow` (`0x40142C`), `_PGSetBorderPat` (`0x4050AB`), `_PGSetBColor` (`0x402B45`) or `_PGSetBorderColor` (`0x405523`) on each group. All but `_PGSetBColor` switch on the group's internal style (`+0x34`): internal 4, 9, 14 and 33 set entry 0 and stop at the first selected entry, and internal 13, 18, 19 and 28 return at once. Each other entry is set with `0x43ED30`, which takes the widths, the pen and whether the box is borderless, changes the size (`+0x38`, `+0x3C`) by the change in `0x43833A`'s room, and makes pen 1500 into 1502 when it clears the borderless flag (`+0x2C` `0x2000`). After the walk `0x406917` calls `0x41A98D`, which starts the status bar's progress meter (string 1003, three steps a group) and measures nothing. In `AssistantAndSubordinate`, Border Style None and then Shadow 3 on B02 take its size from 71 by 53 to 67 by 49 and then 75 by 57, with widths (2, 0, 0) throughout. The cases `*/Style/TextList*`, `*/Style/Stack*` and `*/Style/NoBorderThen*` check the rest.
- Typing over a field: in `Runs.opx`, B02's name has styles from characters 4, 8 and 9; typing `Jowain` or `Q` over it saves only the styles at character 0 (`Runs/Type/*`).
- Selecting: a press goes to `CHF_SelPos` (`0x43ABCA`). A selected box pressed inside its text area (`0x43833A` gives the border's and shadow's room, which groups of internal styles 4, 9, 14 and 33 don't take off) gets flag `0x20` and the press ends there; one pressed outside it gets flag 4, which lets it move. `CHF_SelLine` (`0x43B28B`) selects lines under the rectangle. In `Tree00.opx`, clicking `B03` and then dragging from its middle onto `B05` moved nothing and saved five boxes selected; the same drag from 1 pixel inside its top edge moved it.
- Moving a box: `0x4A5E36` on the button's release calls `0x415177` with the box's place, the target's place and the drop zone. `CHF_InvPos` (`0x43B844`) chooses the zone: 11 before, 12 after, 13 and 14 the same in a column, 18 below. Within a group the box moves with `0x428CFF`. Otherwise it is taken out with `0x4294D2`, inserted with `0x426DD1` or hung in a new group with `0x4281FA`, and the shared sizes are reset with `0x429FB8`. The message is `0x1E`. After the move, `0x479491` locks a block and clears bit 4 of the word at its offset 14. Dragging `B02` of `SilentPositions.opx` frees that block first, so the lock fails and the program skips the flag. The harness stopped there with a bad memory access until WindowsHarness's `GlobalLock` gave NULL for a freed handle, as Windows does.
- The Text menu: Font (401) fills the common Font dialog through `0x4F4910` and sets what it returns through `0x4DF081`. The harness's `ChooseFontA` keeps `CF_NOFACESEL`, `CF_NOSIZESEL` and `CF_NOSTYLESEL` for the parts the script leaves unnamed.
- The Lines menu: `0x41B63B` calls `_PGSetLine` (`0x404CFF`) on each group with a selected line segment (entry below `+0x98`, flag `0x100`), passing the thickness or pattern in a rectangle's second field. Thickness sets the group's `+0xA8` and clears flag `0x800`; None sets `0x800`. Color is `_PGSetLineColor` (`0x405340`), which sets `+0xAC`. Select > Connecting Lines sends message `0x455` to `0x43DB0F`.
- Colour palettes: when the chart has a `0x0090` record, `0x468EC0` sets the flag at `0x531670`, and the save then writes every text run's colour (`0x46DAD9`) and every line's (`0x46F6D2`, from `0x46B5CF`, `0x46BC34` and `0x46C36C`).
- The drawing tools: the press is `0x4A57DC` and the release `0x4A5E36`; `0x4A42B7` limits the drag to the page's margins, and `0x44803B` makes the shape.
- Text boxes: `0x4A74B9` opens the text control, `0x47B10A` measures its lines and `0x47BC30` makes the text box when the typing ends.
- Silent positions anywhere: `_PGGroup` (`0x401D24`) returns at once for a group flagged `0x40` (below such a silent position). For a group flagged `0x20` it skips its own boxes and looks only in the groups below its silent positions, styling a group whose selected boxes are all of it with `_PGSetBranchID`, and otherwise gathering them first with `0x4173B8`. `Samples/Editing/Anywhere.opx` is `Samples/Generated/Structure/SilentPosition.opx` with its boxes' names typed as `B01` to `B04`, so B02 and B03 stand beside a silent position in a group flagged `0x20`, and B03 is its last entry. In it, each group style on B02 changes only the selection (`Anywhere/Style/*`), and Text > Left, Color and Font change nothing (`Anywhere/Text/*`). Copy and Cut of B02 or B03 say that the group would pass 100 boxes, and copy and take out nothing. The Subordinate tool on B01 walks down to the group below the anywhere group's last entry, which is B03 with nothing below it, says "You may be out of memory", and changes nothing. Clear of B01 makes the anywhere group the top group, and with no group below its first entry the save keeps the canvas defaults but writes template 0 as the template for new boxes and the program's own text defaults. The other tools, moves, Clear and typing on it work as on any chart.
- Copy, Cut and Paste: Copy is `0x40A649`. When it isn't Cut and the count of selected boxes equals the count of boxes, it copies the whole document with `0x40A4FD`; otherwise it copies the selection with `0x409C2B`. Paste on boxes is `0x40FD93`. With one box in the store (object `0x66`) and a target without entry flag `0x10` (`+0x2C`), it replaces the target's box object (`0x47566D`, `0x47954D` or `0x40DCAE`) and runs `0x40E00B`, `0x40935B` and `0x40E126`. Otherwise `0x40F279` makes the groups, and `0x427FCA` counts them at the depth and level of the group below, which `0x42932D` took off. `0x4191F5` then joins them with its fourth argument 1, which `0x4190CC` passes to `0x418BFB` as its fifth. With it set, `0x418BFB` keeps silent positions that may stand anywhere (flag `0x20`) by calling `0x4289B6`, where without it `0x416D6F` ends them. `0x4281FA` hangs the result back. `0x40EE23` gives each pasted box its connector slots (`+0xC4`, four of them), copies their connector objects (`0x6B`) and sets flag 2. In the harness, the entries of `AssistantAndSubordinate/Clipboard/CopyB01PasteB03` read through `0x4379C0` show the pasted B01 with its copied sizes, 154 by 148 measured and 158 by 152 stored, counted in level 2. Select > All is command 1101 and Select > Branch 1107. The five cases `*/Clipboard/CopyAllPasteB01` on `Connectors`, `Palette`, `Tree00` and `Tree05`, and `Tree05/Clipboard/CopyGroupB14PasteB01`, show the size limit's message and save the chart as it was with B01 selected.
- Connectors: the router is `0x44FFA1`, called by `0x44F1E4` as the chart is painted, with each box's rectangle inset by its line room. `0x446EFF` and `0x447452` keep each box's four connector slots. In `SilentPositions`, `ConnectPastThenClear` saves a first offset of 87: after Clear, half the gap between the boxes is 44, so the offset set when the connector was drawn is cut to 2 × 44 − 1.
- A new chart: File > New and then typing `Ann Lee` and `Sales` saves template 3 alone after template 0, and its first field definition stays a text field (kind 2); after the Subordinate tool, template 1 is saved again for the new box. The cases `New/Type`, `New/TypeThenSubordinate` and `New/TypeThenAssistant` record it.
- Hiding: `_PGShowPos` (`0x402889`), `_PGShowBr` (`0x40470D`) and `_PGShowPic` (`0x4029A4`) appear in the image only in its export table. No call reaches them and no table holds their addresses, where `_PGSetBorder` and `_PGSetLine` are both in the menu dispatcher at `0x406917`.
- File > New: command 101. With `TEMPLATE.MSO` at `C:\ORGCHART\TEMPLATE.MSO` the program's save equals opening and saving the template. Without it the harness's save is `Samples/Editing/New.opx` with its box's text set to `B01`.

**Cases.** `orgharness.edits` makes every edit in the program and records the SHA-256 of what it saves, about 3,000 cases over the charts in `Samples/Editing`: each tool, Clear, typing, each box style and group style on each base, about 170 moves, the Text, Lines and Chart menus, each drawing tool, connectors between each pair of sides, 256 copies, cuts and pastes, and edits one after another. Before picking the box to paste on, a clipboard case clicks an empty part of the page, because a press on a box already selected opens its text, where Paste pastes text. `EditingTests` makes each edit through the library, saves with `ProgramSave`, and compares the bytes. They all match.
