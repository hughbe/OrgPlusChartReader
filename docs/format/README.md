# The format

This page describes the whole format briefly. The pages it links to have the detail.

## A file in one paragraph

A file is the four bytes `UOCF`, then a stream of **records**, then a 14-byte footer holding two checksums of everything before it. A record is a 16-bit id, a 16-bit length and a payload. Ids from `0x4000` open and close **sections**, which nest and have no length. Everything is little-endian. Measurements are in 1/144 inch.

```
55 4F 43 46                  "UOCF"
0A 0D ll ll 08 08 28 63 ...  record 0x0D0A: the banner
01 00 90 00 90 00 00 00 ...  record 0x0001, 144 bytes: the password record
...
01 40                        section 0x4001 opens
  02 40                      section 0x4002 opens
  ...
  02 60                      section 0x4002 closes (0x4002 + 0x2000)
01 60                        section 0x4001 closes
FF 0F 0A 00 0A 00 ss ss rr rr nn nn nn nn    the footer
```

## What a file describes

A chart is a tree of **groups**. A group is a set of boxes that share a parent box. Each box has text in up to four fields (Name, Title and two comments), a border, a shadow and a fill. Around the tree the file holds the page setup, fonts, default styles, a chart title, connectors the user drew between boxes, and drawing shapes: lines, rectangles, text boxes and pictures.

**The file doesn't say where anything goes.** It stores the tree and the styles, and the program works out every position each time it opens or prints the chart. [Rendering](../rendering/README.md) documents how.

## Pages

| Page | What it covers |
|---|---|
| [Conventions](conventions.md) | Integer types, strings, the two colour encodings, units |
| [The container](container.md) | Signature, records, sections, extended lengths, the footer and its checksums, limits |
| [The structure](structure.md) | Every record in file order, what a reader must find, and the chart model |
| [Records](records/README.md) | The index, and a page for each record |
| [Layout styles](layout-styles.md) | The codes for how a group's boxes are arranged |
| [Name formats](name-formats.md) | The 28 ways a name can be reformatted for display |
| [Pictures](pictures.md) | How the picture records combine, and where pictures come from |
| [The clipboard](clipboard.md) | The OPX file the program puts on the clipboard |
| [Embedded charts](embedding.md) | A chart embedded in a Word, Excel or PowerPoint document, and where to find it |
| [The `.ORG` format](org.md) | Org Plus's older format, which the program imports |
| [The `.OPW` format](opw.md) | Org Plus for Windows's file before OPX: its object store |
| [The property stream](property-stream.md) | OrgPlus 5's own form of a chart, inside its files |
| [Text files](text.md) | The `.TXT` and `.TAB` files the program imports, and the chart it makes of them |
| [Advice for readers](reading.md) | What to tolerate, and what catches readers out |
| [Versions](versions.md) | Editions and builds, and what differs between them |

## Glossary

The program's error messages and exported function names give the original names for many parts of the format. These pages use plainer ones.

| Original name | Here |
|---|---|
| OPX opcode | record |
| CRC | the footer checksums |
| GLOBALINFO | [`0x0FFD` GlobalInfo](records/0x0ffd-global-info.md) |
| global field names | the field definitions in the global `0x4008` section |
| view | the canvas section, `0x4003` |
| view info | [`0x0020` PageInfo](records/0x0020-page-info.md) |
| VIEWUNITS | [`0x0021` ViewUnits](records/0x0021-view-units.md) |
| label setup | a box template, [`0x0023`](records/0x0023-box-template.md) |
| peer group | a group, [`0x0041`](records/0x0041-group.md) |
| position | a box |
| silent position | an invisible box of type 4 that ends an assistant or co-manager group |
| print time code | a [`0x0FFC`](records/0x0ffc-print-time-code.md) record in a box's text |
| amount field | a numeric field (label type 3) |
| titles and footers | the six parts of the chart title, section `0x4009` |
| free object | a drawing shape |
| bitmap data | the picture records |
| aux line, auxiliary line | a connector the user drew, [`0x0055`](records/0x0055-connector.md) |
| connecting line | a line from a parent box to the boxes of a group |
| background box, background line | drawing shapes |
| image | a picture shape |

Other terms these pages use:

| Term | Meaning |
|---|---|
| view unit | the unit of measurement, 1/144 inch |
| canvas defaults | the default border, shadow, layout and line written in the canvas section ([structure](structure.md#defaults)) |
| stem | the vertical line that comes down from a parent box to its group |
| joining line | the horizontal line a group's boxes hang from |
| writer id | the field of [`0x0002`](records/0x0002-0x0003-version.md) that says which edition saved the file |
