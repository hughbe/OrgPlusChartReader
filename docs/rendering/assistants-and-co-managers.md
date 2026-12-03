# Assistants and co-managers

Two arrangements that sit between a parent and its other children: [layout styles](../format/layout-styles.md) 25 and 34.

## Assistants

Assistants are a group of their own below the parent: the assistants, then a **silent position**, a box that isn't drawn ([the chart model](../format/structure.md#silent-positions)). The parent's other children are a group below the silent position.

### The assistants

They are laid out as [pairs](columns.md#pairs-style-3) on a line down from the parent's centre: the first on its left, the near gap from it, the second on its right, and so on in rows.

### They hang closer

The gap above any group comes from its first box's own [`0x0054`](../format/records/0x0054-box-layout.md) offset 10, and the program writes 0 there for assistants.

So an assistant's top is 0 + *o*/2 + offset 12 + *o*/2 = **24** below its parent's outline, where a row's would be 46.

### The silent position and what hangs from it

- The silent position has no size. It stands on the line, from the last assistant's middle down to the lowest reach of the assistants' subtrees.
- The parent's other children hang from it as from any box. Their joining line is offset 10 + *o*/2 below that reach, centred on the line.
- Their stem, or a single child's single line, carries the line on from the last assistant's middle.

So the line runs on down to them, and the assistants' subtrees must clear it **all the way down**, not just to the last assistant's middle.

### Nesting

Assistants can have assistants, and a chart's top group can be assistants.

## Co-managers

Co-managers are a row, like style 0, hung from the parent's joining line.

### The second joining line

A second joining line, `0x0054` offset 12 + *o*/2 below the co-managers, links the middles of their bottom edges:

- a **rise** from each co-manager's outline bottom down to the line, clipped at the box as a stem is;
- the line itself, in pieces between the co-managers' centres, split at the parent's stem.

**Segment numbers.** The segments are numbered as a row's, then the rises, then the second line's pieces. For two co-managers that is 0–4 and 5–8.

### The groups below

The groups below the co-managers hang from the second line, **under the parent's stem**, whichever co-manager the file names as their parent. The file names the first.

- Their joining line is the group's offset 10 below the second line.
- A group of one hangs from it as from an outline 1 above it, so its top is 45 below the line.
- The stem, or a group of one's single line, starts on the second line.
- The group is centred on the stem **by its own row**, even under a top-level box. The parent and co-managers stay centred over the co-managers. So a group whose boxes have their own children can stand off to one side of its subtrees.
- They are a level below the co-managers for [shared sizes](box-size.md#shared-sizes).

## Evidence

- Measured from `Samples/Generated/Structure`, and on trees built record by record. `orgharness.trees` writes assistants and co-managers as the program does, which was checked against the program-written samples (`Structure/CoManagers` for co-managers).
- A top group of assistants: `Samples/Generated/Style/Style28`.
- The co-manager segment numbers were measured by hiding each segment in turn.
