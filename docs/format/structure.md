# The structure

Which records a file holds, in what order, and the chart they describe.

## The whole file

Everything the program writes, in order. `[ ]` marks an optional item and `*` one that repeats.

```
"UOCF"
 0x0D0A  Banner                          absent from the later build's files
 0x0001  Password
 0x0003  VersionA
 0x0002  VersionB
 0x4001  Root section
  0x4002  Document section
   0x4005  Global info section
    0x0010  FieldCount
    0x4008  Field definitions section
     (0x0011 FieldIndex, 0x0012 FieldKind, 0x0060 Text, [pictures], [field extras])*
    0x0FFD  GlobalInfo
   0x4003  Canvas section
    0x0021  ViewUnits
   [0x0090  ColorPalette]                program only
    0x0020  PageInfo
   [0x0091  EmbeddedSize]                program only
    0x0098  Recalculation
    0x0022  PageSetup
    0x0089  DevMode                      optional in the later build's files
    0x009B  FitToPages
    0x400A  Box templates section
     0x0023*  BoxTemplate
    0x400B  Font table section
     ([0x009C FontInfo], 0x0025 FontName)*
    0x4010  Default text style section
     0x0061*  TextStyle
    0x4009  Chart title section
     (0x0026 TitlePartIndex, 0x0060 Text, [0x4010 Text style section])*    six parts
    0x0024  RootGroup
    0x0023  BoxTemplate for new boxes
    0x0052  StartGroupStyle
    0x0053  Border            ┐
    0x0092  Shadow            │
    0x0054  BoxLayout         │ the canvas defaults
    0x0056  Line              │
    0x0093  LineShadow        ┘
    0x0095  ChartFrameBorder
    0x0096  ChartFrameShadow
    0x4006  Groups section
     (0x0041 Group, 0x0042 GroupLayout, [0x0093 LineShadow],
      0x4007 Boxes section, 0x400C Lines section)*
    0x4012  Connectors section
     (0x0055 Connector, [0x0056 Line], [0x0093 LineShadow], [0x0088 Selected], [0x0094 Arrow]*)*
    0x400E  Drawing shapes section
     (0x0083 Shape, records that depend on its type, [0x0097 Anchor], [0x0088 Selected])*
   [0x1000–0x13E7  preserved records]*
  end 0x6003, 0x6002, 0x6001
[slack bytes]
 0x0FFF  Footer
```

The program never writes sections `0x4004`, `0x400D`, `0x400F` or `0x4011`.

Only the first canvas section is read as the chart.

## Sections

| Id | Name | Holds |
|---|---|---|
| `0x4001` | Root | the document |
| `0x4002` | Document | the global info and the canvas |
| `0x4003` | Canvas | the chart: page, fonts, defaults, groups, connectors, shapes |
| `0x4005` | Global info | field definitions and [GlobalInfo](records/0x0ffd-global-info.md) |
| `0x4006` | Groups | every group, depth first |
| `0x4007` | Boxes | one group's boxes |
| `0x4008` | Text fields | field definitions (in `0x4005`), or one box's text (in `0x4007`) |
| `0x4009` | Chart title | the six title parts |
| `0x400A` | Box templates | every [template](records/0x0023-box-template.md) in use |
| `0x400B` | Font table | the [fonts](records/0x0025-0x009c-fonts.md) text styles refer to |
| `0x400C` | Lines | one group's connecting-line segments |
| `0x400E` | Drawing shapes | lines, rectangles, text boxes and pictures |
| `0x4010` | Text style | a list of [text-style properties](records/0x0061-text-style.md) |
| `0x4012` | Connectors | the connectors the user drew |

## What a reader must find

The program refuses a file that lacks any of these:

| Part | Message when missing |
|---|---|
| `0x0003` and `0x0002` before `0x4002` | "not a properly formatted OPX file" |
| `0x0FFD` before the first `0x4003`, if it is there at all | "The GLOBALINFO section of this file does not occur before the first view." |
| `0x0021` before `0x0020`, `0x0022` and `0x0091` in the canvas | "No valid VIEWUNITS found." |
| a `0x400A` section with at least one `0x0023` | "No label setup list was found." |
| `0x0020` | "No view info was found." |
| at least one `0x0025` in a `0x400B` section | "The font list read was invalid." |
| in the field definitions: `0x0011`, then `0x0012`, then `0x0060` for each field | "The global field name section of the file could not be read." |
| in `0x4006`: a `0x0041` before any group or box record, at least one `0x0051` in every group, and a box's records only after its `0x0051` | "The peergroup structure of this file is invalid." |
| in `0x400E`: a `0x0083` before any other shape record | "File has a bad free object format." |

Before `0x4002` the program reads only `0x0001`, `0x0002` and `0x0003`, and skips anything else, the banner and the `0x4001` marker included.

[The record index](records/README.md#what-each-section-reader-handles) lists the ids each section's reader handles. Everything else is skipped.

## The chart model

The chart is a tree of **groups**. A group is a set of sibling boxes that share one parent box.

- Each [group](records/0x0041-group.md) records its id, its parent group, its parent box, how many boxes it has and how many of those are assistants.
- Groups are written depth first: a group, then, for each of its boxes in order, the groups below that box. A parent group always comes before its children. The reader relies on this, because it looks the parent group up by id as soon as the next group begins.
- Boxes are numbered 1, 2, 3… across the whole chart in file order ([`0x0050` BoxIndex](records/0x0050-box-index.md)). The reader finds a group's parent box by searching the parent group for the box with that number.

For example, `Samples/Plus/Level2.opx` holds:

```
Group 0  parent box 0   boxes 1 "Name", 2 "Co Worker", 3 "Other Co-Worker"
Group 1  parent box 1   box  4 "Subordinate"
Group 2  parent box 4   boxes 5 "Assistant" (box type 2), 6 (box type 4, no text)    style 25
```

### Silent positions

A **silent position** is an invisible box of [type 4](records/0x0051-box.md#box-type). It has no text and its template id is `0xFFFF`.

- **A group of assistants ends with one.** The program adds it after the last assistant. It is written like any other box and counted in the group's box count and assistant count. The parent's other children hang below it.
- **OrgPlus 4 puts them in ordinary groups,** with [`0x0041`](records/0x0041-group.md) offset 14 set, each holding a place in the row with groups below it ([silent positions in a row](../rendering/rows.md#silent-positions)).
- **A co-manager group ends with one in memory, but it isn't written.** The writer leaves it out and takes it off the box count; the reader adds it back when [`0x0041`](records/0x0041-group.md) offset 16 is set. Groups below the co-managers hang from this silent position, and are written with the group's first box as their parent box.

## One group

```
0x0041  Group
0x0042  GroupLayout
[0x0093 LineShadow]
0x4007  Boxes section
  one box (below), repeated
0x400C  Lines section
  ([0x0056 Line], [0x0094 Arrow], [0x0094 Arrow], [0x0088 Selected])*
```

### One box

```
0x0050  BoxIndex
0x0051  Box
[0x0087 PictureBox]              the box shows a picture (program only)
[0x0088 Selected]                the box is selected
[0x009A ExcludeFromCalculations] program only
0x0053  Border
0x0092  Shadow
[0x0054 BoxLayout]               only when it differs from the canvas default
[0x4008 Text fields section]     absent for a silent position
  (0x0011 FieldIndex, [pictures], [field extras], 0x0060 Text, [0x4010 Text style section])*
```

The records after a `0x0051` apply to that box. Before any of them is read, a box starts with the canvas defaults for its border, shadow and layout, the default fill, and template id −1.

### The lines section

A group's lines section styles the segments of its **connecting lines**: the lines from the parent box to the group's boxes. The program writes an entry for a segment only when that segment's line differs from the group's default, which is why the section is empty in every sample from the later build.

Each [`0x0056` Line](records/0x0056-line.md) names its segment by a zero-based number at offset 6. The number of segments is at [`0x0042`](records/0x0042-group-layout.md) offset 10. For a group laid out as a row:

| Segment | Line |
|---|---|
| 0 | the stem below the parent |
| 1 to *n* | the drops to the group's *n* boxes, in order |
| *n* + 1 onwards | the pieces of the joining line, left to right |

Other arrangements number theirs differently: see [connecting lines](../rendering/connecting-lines.md#segment-numbers).

When reading:

- a `0x0056` for segment 0 sets the thickness and colour of **all** the group's lines;
- one for any other segment sets only that segment's line style;
- one whose number isn't below the group's segment count is ignored;
- a [`0x0088`](records/0x0088-selected.md) selects the segment whose number is its value;
- an [`0x0094`](records/0x0094-arrow.md) puts an arrowhead on the segment it names.

## Connectors

Each connector is a [`0x0055`](records/0x0055-connector.md) followed by the records that style it. The program writes them in this order, and reads them in any:

| Record | Written when |
|---|---|
| `0x0056` Line | the connector's line differs from the canvas default |
| `0x0093` LineShadow | its shadow differs from the canvas default |
| `0x0088` Selected | it is selected |
| `0x0094` Arrow | once for each arrowhead |

Each connector starts from the canvas default line and line shadow.

## Drawing shapes

Each shape starts with a [`0x0083` Shape](records/0x0083-shape.md). What follows depends on its type:

| Type | Following records |
|---|---|
| 1 rectangle | `0x0053` Border, `0x0092` Shadow, `0x0084` Fill |
| 2 text box | `0x0053` Border, `0x0092` Shadow, `0x0084` Fill, `0x0060` Text, `0x4010` Text style section |
| 3, 4, 5 lines | `[0x0056 Line]`, `[0x0093 LineShadow]` (each only when it differs from the canvas default), then an `0x0094` Arrow for each arrowhead |
| 6, 8 pictures (program only) | `0x0053` Border, `0x0092` Shadow, then the [picture records](pictures.md) |

After these come an [`0x0097` Anchor](records/0x0097-anchor.md) if the shape is anchored to a box, and an `0x0088` if it is selected.

**Order.** The program keeps connectors and shapes in one drawing list. The shapes section is written from the end of that list to its start, skipping connectors. The connectors section is written from the start to the end, skipping everything else. In memory a connector is a shape of type 7; it is never written in the shapes section.

## Defaults

The canvas section holds five default records: `0x0053`, `0x0092`, `0x0054`, `0x0056` and `0x0093`. Some records are written for an object **only when they differ** from these:

| Record | Compared with |
|---|---|
| `0x0054` BoxLayout on a box | the canvas `0x0054` |
| `0x0056` Line on a group's segment, a connector or a drawn line | the canvas `0x0056` |
| `0x0093` LineShadow | the canvas `0x0093` |
| text-style properties | the canvas `0x4010`, and the run before ([text styles](records/0x0061-text-style.md)) |

So a missing record means "the same as the default", not "none". A reader starts each object from the canvas defaults and applies the object's own records over them. `Samples/Lines/Line.opx` has no `0x0056` for its line, so the line has the default thickness of 2.

**A canvas without them.** The canvas defaults are optional too. Without `0x0054` the program keeps a new chart's: a box 180 by 36 with gaps of 22, 22, 22 and 14 ([`0x0054`](records/0x0054-box-layout.md)). So do the other four: a box with no border or shadow of its own gets a single black border and no shadow, and a line with no records of its own is solid black, 2 thick, with no shadow (`test_missing_canvas_defaults_are_a_new_charts`, `Chart_BoxesWithoutRecordsOnACanvasWithout_AreANewChartsBoxes`). OrgPlus 5's [preview](records/0x4023-embedded-document.md) has none of the five.

**Where the defaults come from.** They aren't settings of their own. When a save starts, the program takes them from the first box of the starting group (the group [`0x0024`](records/0x0024-root-group.md) names):

- that box's border, shadow and layout become the canvas `0x0053`, `0x0092` and `0x0054`;
- its template becomes the canvas `0x0023`;
- its group's line and line shadow become the canvas `0x0056` and `0x0093`, if the group has connecting lines. Otherwise they are a 1 point solid line in the default colour and no shadow.

## Preserved records

After the drawing shapes the program writes back, unchanged, a kind of object it never creates itself. Object number *n* (0–999) becomes record `0x1000 + n`, so these have ids `0x1000`–`0x13E7`. Org Plus for Windows 3.0 makes one, the calculation order of its formulas, as `0x1000`. See [`0x1000`](records/0x1000-preserved.md).

## Partial files

The same routine writes a chart for the [clipboard](clipboard.md) and for a partial copy. It then writes the canvas section without the connectors and drawing shapes sections, and with only the copied groups.

## Evidence

- The required parts and their messages come from the open path: the header check at `0x48C2BD` and the section readers, whose messages are string resources `0x5DD`–`0x5EF`.
- The lines-section writer loops over the group's segment table (20-byte entries) and passes the loop counter as the segment number.
- The save set-up routine (`0x46EE16`) copies the canvas defaults from the starting group's first box.
- A canvas without its defaults: in `Generated/Structure/CoManagers.opx`, a canvas `0x0054` with a horizontal gap of 100 moves the boxes apart; deleting that record puts them back where the original draws them, and so does deleting all five defaults (`test_missing_canvas_defaults_are_a_new_charts`, `Chart_CanvasWithoutDefaults_UsesThoseOfANewChart`). The 1995 build saves an OrgPlus 5 preview with the five records of a new chart.
