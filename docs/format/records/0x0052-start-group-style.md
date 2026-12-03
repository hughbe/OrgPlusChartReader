# `0x0052` StartGroupStyle

The layout style of the group the chart starts from.

| | |
|---|---|
| Length | 2 |
| Found in | `0x4003` |
| Status | ignored on read |
| C# | `StartGroupStyleRecord` |

## Layout

A single `u16`: the [layout style](../layout-styles.md) of the group that [`0x0024`](0x0024-root-group.md) names.

It is 0 in the later build's samples. In `Samples/Generated` it is 2, 3, 4, 5, 6 or 25 after a style has been applied to the whole chart: the new style's file code.
