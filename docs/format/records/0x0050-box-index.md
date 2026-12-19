# `0x0050` BoxIndex

Starts a box and gives it its number.

| | |
|---|---|
| Length | 2 |
| Found in | `0x4007` |
| C# | `BoxIndexRecord` |

## Layout

A single `u16`: the box's one-based number within the whole chart. The program writes them in order through the file, but the reader doesn't need them in order or without gaps ([numbering](#numbering)).

The number is how other records name a box: a group's parent box ([`0x0041`](0x0041-group.md) offset 8), a connector's ends ([`0x0055`](0x0055-connector.md)) and a shape's anchor ([`0x0097`](0x0097-anchor.md)). Each of those gives the box's group id as well, and the reader looks for the number within that group.

The [`0x0051` Box](0x0051-box.md) that follows takes its number from this record.

## Numbering

When the 1995 build saves a chart, it numbers the boxes again, from 1. It goes through the groups in the order it writes them, a group before the groups below it: each group's positions in order, silent positions included, then each group below, in the order of the positions they hang from. A [co-manager group](0x0041-group.md)'s last position, which is silent, takes a number but isn't written, so the numbers written have a gap there.

The save writes the new numbers everywhere a box is named: in `0x0050`, in each group's parent box, in each connector's ends and in each anchor. The number of boxes, the unwritten ones included, goes in [`0x0020`](0x0020-page-info.md) offset 2.

## Reading

The reader takes the number as the box's name within its group, and looks a box up by its group id and number.

## Evidence

- The save numbers the boxes with `0x46FD2F`, called from `0x46FC48`, which counts them into `0x53166C`; the group writer `0x46B5CF` leaves out a co-manager group's last position, and its child groups take the order of position 0. `0x46F7CF` and `0x46F9CA` build the field tables used with them.
- `ProgramSaveTests` compares the C# save, which numbers the boxes the same way, with what the program saved for every sample and 600 corpus charts.
