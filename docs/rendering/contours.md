# Contours

How the program packs subtrees side by side. Every group's layout ([rows](rows.md), [columns](columns.md), [stacks](lists-and-stacks.md)) leaves a **contour** of its subtree, and the group above packs its subtrees by their contours.

## What a contour is

A contour has a left side and a right side. Each side is a list of **steps** from the subtree's top down. A step has a height and a reach: how far the subtree reaches on that side over the step, measured outward from the subtree's origin. A side also keeps its total height and which step is its last in use.

Each side has room for *d* + 7 steps, *d* being how many levels the subtree goes down. Steps that would pass the room are folded into the last: its height grows by theirs, and it keeps the largest reach.

A reach is never more than 2,881: one past 2,880, the width of the largest chart (20 inches).

The stem down from a parent and the joining line its boxes hang from are steps like any other. A row's first step on each side is its stem; the joining line and the boxes follow.

## Packing a row

A row's contour starts as its first subtree's, moved one step down to leave the first step for the row's stem. Then, for each next subtree:

1. **Clearance.** Wherever a step of the row's right side (its stem aside) and a step of the next subtree's left side overlap vertically, the subtree must stand the two reaches apart. It stands at the largest of these, and never left of the row's origin.
2. **Merging.** The row's right side becomes the subtree's right side. Where the row is deeper, the row's own right side carries on below the subtree's. Where the subtree is deeper, the row's left side carries on down the subtree's left side.

## The outline

A group's rectangle comes from its contour. It runs from the widest reach of the left side to the widest of the right, and down the contour's height, measured from where the group's line is.

## Slips the program makes

Taking the first step off a contour (as a chain of assistants does) clears the height of the left side's step numbered by the right side's last, not the left side's own. A reader that matches the program keeps the slip.

## Evidence

- The routines, by address (indexed in [the program](../reverse-engineering/program.md#sizing-and-layout)):

  | Address | What |
  |---|---|
  | `0x4358C0` | the right side: `0x40` + 8*d* bytes after the left |
  | `0x4358DA` | the clearance |
  | `0x4367DB` | starts a row with its first subtree |
  | `0x435A1E` | merges the next subtree |
  | `0x436768` | clears a contour |
  | `0x435F7C` | makes room for a new step below the first |
  | `0x436D8E` | takes the first step off, with the slip |
  | `0x436BF7` | the group's rectangle (`+0x1C`) from its contour |
  | `0x4360FD` | puts the row's stem and joining line on top |

- A group keeps its contour in its block at offset `+0xA4`, and *d* at `+0x94`. A side is a header of two integers (height, last step) and then its steps, two integers each. `Harness/ghidra/layout.h` declares them.
- `python -m orgharness.contours` records calls of the seven contour routines. It records them while the program lays out charts, and also calls the routines directly on random contours. 17,097 cases were recorded from the 726 generated samples and 320 random trees with seed 11 (40 calls a chart at most), plus 1,500 random calls of each routine (seed 1). The C# `Contour` (`Explorer/OrgPlusChartReader/Rendering/Layout/Contour.cs`) matches every one (`ContourTests`, `Data/contours.json`). Replacing the slip with what was meant changes 1,468 of the 1,542 recorded first-step removals.
- When a row starts, the steps past the first subtree's keep no height, but they keep reaches (the first subtree's, moved).
