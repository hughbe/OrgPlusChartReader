# `0x0050` BoxIndex

Starts a box and gives it its number.

| | |
|---|---|
| Length | 2 |
| Found in | `0x4007` |
| C# | `BoxIndexRecord` |

## Layout

A single `u16`: the box's one-based number within the whole chart, counted in file order.

The number is how other records name a box: a group's parent box ([`0x0041`](0x0041-group.md) offset 8), a connector's ends ([`0x0055`](0x0055-connector.md)) and a shape's anchor ([`0x0097`](0x0097-anchor.md)). Each of those gives the box's group id as well, and the reader looks for the number within that group.

The [`0x0051` Box](0x0051-box.md) that follows takes its number from this record.
