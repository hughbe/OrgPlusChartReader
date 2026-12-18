# Rendering

How Microsoft Organization Chart turns the records of a file into a picture: where it puts each box, how big it makes it, and what it draws.

A file doesn't store where anything goes. A reader that wants to show a chart has to lay it out the way the program does. The aim of these pages is a renderer whose output matches the program's unit for unit, and the C# renderer in [`Explorer/OrgPlusChartReader/Rendering`](../../Explorer/OrgPlusChartReader/Rendering) does, on every chart it is tested against ([the library](../library.md)).

Everything here describes the **1995 build**, measured from what it prints. See [where the rules come from](#where-the-rules-come-from).

## The steps

A renderer works in this order, and the pages follow it.

| Step | Page |
|---|---|
| 1. Measure text: fonts, line heights, wrapping | [Text](text.md), [the text control](text-control.md) |
| 2. Size each box from its text, then share sizes across each level | [Box size](box-size.md) |
| 3. Work out what each box occupies: its outline and its shadow's room | [What a box occupies](reach.md) |
| 4. Place each group's boxes under its parent, by the group's layout style ([how the program goes through the groups](groups.md)), packing subtrees by their [contours](contours.md) | [Rows](rows.md), [Columns, pairs and fours](columns.md), [Text lists and stacks](lists-and-stacks.md), [Assistants and co-managers](assistants-and-co-managers.md) |
| 5. Place the whole chart on the page | [The page](page.md) |
| 6. Run the connecting lines between the placed boxes | [Connecting lines](connecting-lines.md) |
| 7. Route the connectors the user drew | [Connectors](connectors.md) |
| 8. Place the drawing shapes | [Drawing shapes](shapes.md) |
| 9. Draw it all, in the program's order | [Drawing](drawing.md) |
| 10. Turn the drawing into pixels | [Rasterising](rasterising.md) |

## Terms

| Term | Meaning |
|---|---|
| view unit | 1/144 inch. Everything is in view units. A point is two. |
| rectangle | a box's own rectangle, which its border is drawn around |
| outline | the outside edge of what the border pen paints |
| reach | the outline plus the room the box's shadow reserves. Boxes are packed by their reach. |
| contour | a subtree's left and right sides, as steps of a height and a reach ([contours](contours.md)) |
| *o* | the outer width of a box's border: 2 for the default 1 point border |
| stem | the vertical line down from a parent box |
| joining line | the horizontal line a group's boxes hang from |
| drop | the vertical line from the joining line to a box |
| near gap | the distance from a column's vertical line to the near edge of a box beside it |
| level | a box's depth in the tree |

Positions are measured on outlines unless a rule says otherwise.

Record fields are written as, for example, `0x0054` offset 14. With the program's defaults the spacing values are:

| Field | Default |
|---|---|
| [`0x0054`](../format/records/0x0054-box-layout.md) offset 10, parent to joining line | 22 |
| `0x0054` offset 12, joining line to boxes | 22 |
| `0x0054` offset 14, between boxes | 22 |
| `0x0054` offset 16, between stacked boxes | 14 |
| template insets | 8 |
| border outer width *o* | 2 |

## Where the rules come from

The harness runs the 1995 `ORGCHART.EXE` in an emulator and has it **print the chart into a metafile**: the picture an OLE host such as Word gets. It then reads the metafile back as plain shapes in page view units: rectangles, lines, polygons and text, each with its pen, brush and font.

Two kinds of chart are measured:

- the samples, including the program-written ones in `Samples/Generated`;
- charts built record by record for the purpose, of any tree shape, with each box's text set to its number so the picture shows where every box went.

Each page ends with an **Evidence** section saying what its rules were measured on, and where in the program they were read.

### The goldens

`orgharness.goldens` prints every sample and writes what the program drew to [`Explorer/OrgPlusChartReader.Tests/Data/layouts.json`](../../Explorer/OrgPlusChartReader.Tests/Data/layouts.json): for each chart, every rectangle, line, polygon and string, and every bitmap (`StretchDIBits`) with its place, its size and a digest of its pixels as `orgharness.dib` decodes them. It draws over an area of 20 pages by 10, so the goldens hold the whole of each chart, every page of it. The C# `LayoutTests` compare the renderer against them.

Run it again after changing a sample. `--jobs` shares the samples among that many copies of the program; 8 take about 20 seconds:

```bash
cd Harness && .venv/bin/python -m orgharness.goldens ../Explorer/OrgPlusChartReader.Tests/Data/layouts.json --jobs 8
```

| Option | Does |
|---|---|
| `--trees N` | first builds N random trees, has the program open and save them, and keeps them in `Samples/Generated/Trees` |
| `--styled N` | the same with a random layout style per group, in `Samples/Generated/StyledTrees` |

### Limits of the method

- **Other builds haven't been measured.** Whether the later build or Org Plus lay a chart out identically isn't known ([versions](../format/versions.md)).
- **Only the eight layout styles of Microsoft's edition are covered.** What the Org Plus styles look like is described in [layout styles](../format/layout-styles.md#the-org-plus-styles), but not measured.
- **The page is the harness's printer's**: Letter, portrait. See [the page](page.md).
- **Text is measured with the fonts on macOS**, which are the same Microsoft core fonts. Results can differ from real GDI by a unit of rounding.
- **Pixels haven't been compared** with what Windows paints ([rasterising](rasterising.md)).

No layout or drawing rule is known to be open. See [open questions](../reverse-engineering/open-questions.md).

## Evidence

The metafile routine is at `0x4CF20C`. `orgharness.app.OrgChart.open(..., metafile=True)` calls it with an area to draw, by default the first page: 0, 0, 1224, 1584. `orgharness.app.WHOLE_CHART` is the 20 × 10 page area. `orgharness.scene.Scene` reads the metafile back.
