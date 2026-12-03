# `0x0024` RootGroup

The id of the group the chart starts from.

| | |
|---|---|
| Length | 2 |
| Found in | `0x4003` |
| C# | `RootGroupRecord` |

## Layout

A single `u16`: a group id, as at [`0x0041`](0x0041-group.md) offset 2.

The writer starts the groups section from the group with this id, and the reader stores the value back. It is 0 in every saved chart.

When only part of a chart is written, for a [copy](../clipboard.md), it is the id of the group the copy starts from.

The canvas defaults are taken from this group's first box ([defaults](../structure.md#defaults)).
