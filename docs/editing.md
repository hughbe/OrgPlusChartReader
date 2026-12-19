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

A new chart's window starts with the box's text open for typing.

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
- **Manager**: the new box takes the clicked box's place, and the clicked box goes into a new group below it, keeping what hung below it. On a co-manager, or on the only assistant, the new box goes above the whole group.

A new group takes the chart's default group style and its stem parameter (`0x0FFD` offsets 14 and 16). Styles above 28 become style 0.

## Deleting boxes

Edit > Clear takes the selected boxes out, one group at a time from the top. What hung below a box taken out moves up into its place. Groups emptied go, and groups left with one box stop having silent positions anywhere. Co-managers left with one box stop being co-managers: the group gets style 0 and loses its silent position, and what hung below the silent position hangs below the remaining box.

When the selection is every box, the chart keeps its top box, with the text of every field emptied, and that box becomes the current box.

## Typing a box's text

Typing into a selected box opens its text for editing and replaces its first field; Tab moves to the next field. Opening the text takes the selection away and leaves the current box's group unset (`0x0FFD` writes -1). When the editing ends the box is measured again.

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

A border or shadow command measures the box again; a colour command doesn't.

## Group styles

The Styles menu styles each group whose boxes are selected. Its commands are 300 + the internal style ([layout styles](format/layout-styles.md)). Select > Group first selects every box of the clicked box's group, leaving out its silent positions, and every line of the group. It unsets the current box's group and keeps its place.

A group style:

- sets the group's style, clears its stem offset and its parent placement, and for styles 23, 25 and 29 its gap above the line, or for 24, 26 and 32 its stem above the row;
- for a text list (13) aligns every field of every box left, and for style 18 right;
- keeps the stack gap only for styles 4, 9, 13, 14, 18, 19, 28 and 33;
- gives the group's lines after the first the first line's settings;
- makes the box above enclose the group for styles 19 and 28, and hang a chain for styles 24, 26 and 32.

The menu refuses a style under 23, and co-managers, for an assistant ("You cannot change the style of an assistant position"). It then sets the chart's default style for new groups instead (`0x0FFD` offset 14, or offset 18 for the styles 23 to 33), as it does whenever a command styles nothing.

A group below a silent position of a group whose silent positions may stand anywhere is styled from that group.

**The assistants' style (325)** makes a group a group of assistants. The group gets a silent position last if it has none, and co-managers stop being co-managers first. The box above is flagged so that, when the menu reaches its group, the two groups of assistants join, and a group above with silent positions anywhere joins its groups. The menu reaches the groups above after the group selected. A group already of the style is left alone.

The silent position this adds takes its size from memory the program never sets (see Evidence). The C# library saves 0 there.

## Co-managers

Styles > Co-managers (334) gives the group a silent position last if it has none. The groups below its boxes are taken off them and gathered into one group, which hangs below that silent position:

- the first group is kept as it is;
- when a second one comes, the gathered group becomes a group with silent positions anywhere: its boxes go into a copy of it, which hangs below a silent position, and the new group hangs below a second;
- each later group hangs below a silent position of its own, and a group that already has silent positions anywhere gives the gathered group its entries;
- groups of assistants merge instead.

The groups below must all be shown or all hidden; otherwise the program refuses.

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

## Versions

Everything here is about the 1995 build. Org Plus has its own editing commands, which haven't been run.

## Evidence

**Routines.** Each is listed in [the program's routines](reverse-engineering/program.md#editing).

- The box tools: `0x4140DD` takes the click and `0x41179E` makes the box. A tool then runs `0x43F494` (sizing), `0x4375BE` (layout) and `0x41A77F` (pages). `0x4381F6` marks the groups stale up the tree.
- Edit > Clear (command 211): `0x40D3EA`, which takes boxes out with `0x40C548` and joins groups with `0x408ED3`. Clearing every box: `0x4AEB3A`.
- Typing: the first `WM_CHAR` goes to `0x49E2D9`, then `0x4C8E27`. The refusal goes through `0x48141B`, `0x4811B3` and `0x4AE776` (string 21).
- The Styles menu: `0x41B63B`, which walks the groups with `0x401000`. The walk visits a group after the groups below it and calls `_PGGroup` (`0x401D24`) or, for 325 and 331, `_PGAsst` (`0x40578C`). Both style a group with `_PGSetBranchID` (`0x405C9F`). `0x41CA83` refuses styles for assistants (message `0x1C`), and `0x41C995` sets the default. Select > Group is `CHF_SelMsgL` (`0x43A4CA`) with message `0x452`. Text alignment: `0x4DA77C`.
- The assistants' style: `0x417E0C` adds the silent position with `0x426DD1`, passing a rectangle on its stack that it never sets. In the harness the size saved is a heap address subtracted from a stack address, for example 63316 by 1060 in `Tree00/Style/Style28`. The harness records these sizes (`silent_sizes` in its cases), and the test puts them in place of the 0 the library saves before comparing.
- Co-managers: `0x4194DC` gathers the groups with `0x419774`, which splits a group with `0x417636`, adds a silent position with a group below it with `0x4289B6`, and merges groups of assistants with `0x4191F5`.
- Moving a box: `0x4A5E36` on the button's release calls `0x415177` with the box's place, the target's place and the drop zone. `CHF_InvPos` (`0x43B844`) chooses the zone: 11 before, 12 after, 13 and 14 the same in a column, 18 below. Within a group the box moves with `0x428CFF`. Otherwise it is taken out with `0x4294D2`, inserted with `0x426DD1` or hung in a new group with `0x4281FA`, and the shared sizes are reset with `0x429FB8`. The message is `0x1E`.
- File > New: command 101. With `TEMPLATE.MSO` at `C:\ORGCHART\TEMPLATE.MSO` the program's save equals opening and saving the template. Without it the harness's save is `Samples/Editing/New.opx` with its box's text set to `B01`.

**Cases.** `orgharness.edits` makes every edit in the program and records the SHA-256 of what it saves, about 870 cases over the charts in `Samples/Editing`: each tool, Clear, typing, each box style and group style on each base, about 170 moves, and edits one after another. `EditingTests` makes each edit through the library, saves with `ProgramSave`, and compares the bytes. They all match.
