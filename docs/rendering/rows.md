# Rows

The default arrangement, [layout style](../format/layout-styles.md) 0: a group's boxes side by side under a horizontal joining line. This page also covers how far below its parent any group starts.

## Levels

Below each parent:

| | Distance |
|---|---|
| the **joining line** | `0x0054` offset 10 + the group's `0x0042` offset 6 + *o*/2 below the bottom of the parent's reach |
| the group's boxes | `0x0054` offset 12 + *o*/2 below the joining line, measured to their outlines, plus their own shadow's room above |

With the defaults a box's children start 46 below its outline.

The gap above a group, offset 10, is its **first box's own**. The program writes 0 there for assistants, which is why they [hang closer](assistants-and-co-managers.md#assistants).

For the top-level boxes see [down the page](page.md#down-the-page).

## Packing

A group's boxes are placed left to right.

**Subtrees are packed row by row, not by bounding box.** Each box's whole subtree is packed against its left neighbours' subtrees: at every level, neighbouring reaches are `0x0054` offset 14 + *o* apart, where *o* is the outer border width of the box being placed. That is 24 with the defaults.

So a childless box sits right beside a neighbour whose children spread out below it.

**Space before a box.** [`0x0051`](../format/records/0x0051-box.md) offset 20 adds that much before a box along its row: 50 makes the gap 74. It does nothing before a group's first box.

## The parent's position

| Parent | Centred over |
|---|---|
| a **top-level box** | the full horizontal span of its children's subtrees: every level below it |
| **any other** parent | the span of its **children's row** only. Its grandchildren and below don't count, even when they spread further. |

Then, for both:

- the parent is kept at least 10 inside the centres of its first and last child;
- a group of one box is always under its parent's centre;
- centring takes the floor of the midpoint.

## Stem position

[`0x0042`](../format/records/0x0042-group-layout.md) offset 16 moves the stem, and the parent with it.

| Value | The parent stands |
|---|---|
| 0 | centred, as above |
| 1 | over its first child, kept 10 inside that child's centre |
| 2 | over its last child, kept 10 inside that child's centre |
| `0xFFFF` | so that the stem comes down 21 units left of the last box's outline, for any number of boxes, width and gap |

With `0xFFFF` the program doesn't use the position stored at `0x0042` offset 2. It only copies it and writes it back.

## Evidence

- Measured with the default style on the program-written samples and 26 random trees.
- The two centring cases show in the random trees. In `Trees/Tree27`, box 3's children run from 534 to 2055, but one child's own children reach out to 393. Box 3 is centred over 534..2055, while the top-level box above it is centred over 393..2055. In `Trees/Tree02` the line from box 2 comes down at 1434, the middle of its children's row (955..1914), not of their subtrees (533..1914).
- Space before a box: `Samples/Generated/Layout/SpaceBefore`. `0x0051` offset 24 does nothing.
- Stem position: measured on a group of three. Org Plus offers stems 1 and 2 as style variants: commands 340 and 350, which aren't on Microsoft's menu, apply style 0 with stems 1 and 2, and 342 and 352 do the same for style 1.
- The row routine is at `0x421E72`.
