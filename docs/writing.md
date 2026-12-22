# Writing a file

What a writer has to get right for Microsoft Organization Chart to open its file and leave it unchanged.

This page gathers the rules a writer needs, which are otherwise spread across the format pages, and what the program changes when it saves a chart it opened. The C# library writes a chart's records back as they are ([writing a file](library.md#writing-a-file)): it keeps a file it read byte for byte, but it doesn't check these rules for records that were changed or added. `ProgramSave.Apply` makes the changes the program makes. The Python harness also writes files (`orgharness.trees` builds a chart record by record, and `orgharness.mutate` edits one).

The test of a writer is the program itself: open the file in the 1995 build in the harness, save it, and compare. A file the program opens and saves back byte for byte is one it fully accepts.

## The container

- Start with `UOCF`. End with the [footer](format/container.md#footer), with both checksums computed over everything before it. The program refuses a file whose checksums are wrong.
- Never write an empty record: a zero length makes the item a section marker.
- Keep every record under `0xFFFE` bytes. Don't use the extended length.
- Don't leave slack bytes. Truncate the file.

## The header

- Write [`0x0003`](format/records/0x0002-0x0003-version.md) with version 1001, then `0x0002`. Both are required.
- **Write 4 as the writer id** (`0x0002` offset 2). Any other value makes the program [convert the chart](format/versions.md#opening-a-chart-from-another-edition) and tell the user what it changed.
- Write [`0x0001`](format/records/0x0001-password.md) with a password flag of 0.
- The [banner](format/records/0x0d0a-banner.md) is optional.

## What must be there

Every part in [what a reader must find](format/structure.md#what-a-reader-must-find), in the order of [the whole file](format/structure.md#the-whole-file). In particular:

- [`0x0021`](format/records/0x0021-view-units.md) first in the canvas, as `{8, 0, 144, 100}`;
- [`0x0020`](format/records/0x0020-page-info.md) with character set 1;
- [`0x0022`](format/records/0x0022-page-setup.md) with layout direction 0;
- a `0x400A` section holding every template a box uses, and a `0x400B` section with at least one font;
- field definitions as `0x0011`, `0x0012`, `0x0060`, in that order, for each field.

[`0x0FFD`](format/records/0x0ffd-global-info.md) is optional, but if written it must come before the canvas.

## Groups and boxes

- Write groups depth first, each parent group before its children.
- Number boxes 1, 2, 3… in file order.
- Give every group at least one box.
- **End every assistant group with a silent position**: a box of type 4, with template id `0xFFFF` and no text section, counted in both the box count and the assistant count.
- **Don't write one for a co-manager group.** Set [`0x0041`](format/records/0x0041-group.md) offset 16 instead, and write the groups below with the co-manager group's first box as their parent.
- Set both sharing flags ([`0x0051`](format/records/0x0051-box.md) offsets 10 and 12) on every ordinary box, and clear them on a silent position.
- A box's [`0x0054`](format/records/0x0054-box-layout.md) sets its group's spacing. Write 0 at offset 10 for assistants and silent positions, as the program does.

## Defaults

The canvas defaults are compared with each object's own records ([defaults](format/structure.md#defaults)). A writer can write every record on every object. To match the program byte for byte, take the defaults from the first box of the root group and leave out the records that equal them.

## Stay inside what Microsoft's edition supports

Use only:

- the eight [layout styles](format/layout-styles.md#the-styles-of-microsofts-edition): 0, 2, 3, 4, 5, 6, 25 and 34;
- the twelve [border styles](format/records/0x0053-border.md#border-style) in the table. Other values read back as the 1 point default;
- four fields, of kinds Name and Text.

Features Microsoft's edition has no command for (rounded boxes, arrowheads, anchors, wrapping and the rest in [the table](format/versions.md#features-only-org-plus-has)) are drawn and kept when the writer id is 4.

## Things that break the program

| Don't | Because |
|---|---|
| put text in a [title part](format/records/0x0026-title-part-index.md) other than 1 | parts 0, 2, 3 and 5 hang the program; part 4 is never drawn |
| write a [picture chunk](format/records/0x0085-picture-data.md) with 32 768 bytes of data or more | the reader takes the length as signed and refuses the file |
| write a rectangle, or a horizontal or vertical line, under 10 units ([shapes](format/records/0x0083-shape.md#minimum-size)) | the file doesn't open |
| let the chart lay out larger than about 20 × 15 inches ([maximum size](format/reading.md#maximum-chart-size)) | the file is refused |
| put a silent position anywhere but the end of an assistant group | "Illegal silent position found in file." |
| give text to a Picture field in any box | the file is refused |
| write run properties out of order of character position | later ones are ignored |
| give a box more than four connectors, or connect a box to itself | the program refuses to draw them |

## Text

- End every string with a NUL.
- Keep a field's text and its style runs under 29 000 bytes.
- Every box, title part and text box needs its own alignment property, because the canvas default's value [isn't a real alignment](format/records/0x0061-text-style.md#the-alignment-default).
- The chart's name format goes in the canvas default text style; every other style section carries property `0x08` as 0 ([name formats](format/name-formats.md#where-the-format-is-kept)).

## What the program changes

When the 1995 build opens a chart and saves it, it writes the chart as it holds it, not as it read it. These are the differences, in the order of the file. A chart that already has them comes back unchanged.

- **The container.** No slack bytes before the footer. The [banner](format/records/0x0d0a-banner.md) is the program's own. Records no section reader takes are dropped ([what each section reader handles](format/records/README.md#what-each-section-reader-handles)).
- **A chart from another edition** is converted ([opening a chart from another edition](format/versions.md#opening-a-chart-from-another-edition)).
- **Field definitions** are written as they were read ([reading](format/records/0x0010-0x0012-field-definitions.md#reading)): an unknown kind becomes Text, and a chart with no Name field gets one.
- **[`0x0FFD`](format/records/0x0ffd-global-info.md)** has version 4 and the two export flags set. The current box is the last selected box in a walk down from the top group, and offset 24 counts the selected boxes. At Size to Window the [magnification](format/records/0x0ffd-global-info.md#magnification) is what fits the pages in the program's window.
- **Fonts** are the installed fonts the program matched them to, each a `0x009C` then a `0x0025` ([fonts](format/records/0x0025-0x009c-fonts.md)).
- **Templates.** Each box gets the template of the fields it fills, which the save adds when the chart has none by that number. Every template is written again from its compiled lines, which drops what the compiler ignored ([saving](format/records/0x0023-box-template.md#saving)).
- **Box numbers** are given again in the order the groups are written, and every record that names a box uses the new number ([numbering](format/records/0x0050-box-index.md#numbering)).
- **Box types** follow the group: a box the open made a silent position is saved as one, without its text ([box type](format/records/0x0051-box.md#box-type)).
- **The canvas defaults** come from the top box and its group, and each box's `0x0054`, each group's `0x0093` and each segment's `0x0056` is written only where it differs from them ([defaults](format/structure.md#defaults)).
- **The page setup** has the centring, margins, edge allowance and anchor as the open's pagination left them, and the orientation and paper of the printer settings ([`0x0022`](format/records/0x0022-page-setup.md)). The printer settings are always written; with no printer installed they are the program's own ([`0x0089`](format/records/0x0089-dev-mode.md#with-no-printer)). `0x009B` follows them, 1 page by 1 when the chart had none.
- **Canvas records** a new chart has are added where they are missing: `0x0098`, `0x0095` and `0x0096`.
- **Drawing objects.** Shapes are where the open left them, text boxes sized to their text and every shape kept on the page, so an edge stored below 0 comes back as a large number ([where a shape starts](rendering/shapes.md#where-a-shape-starts)). Rectangles, text boxes and pictures get their borders and shadows as the open made them ([borders](rendering/shapes.md#borders)), and a picture's `0x0080` sizes come from its rectangle ([pictures](rendering/shapes.md#pictures)). A drawn line's `0x0056` and shadow are written only where they differ from the canvas default line. An anchor holds the offsets the shape is drawn at ([`0x0097`](format/records/0x0097-anchor.md#saving)). Only the last shape, or with none the last connector, is selected ([`0x0088`](format/records/0x0088-selected.md)).
- **Bytes the open doesn't read** are written as 0: a line's and a border's colour `HH` word, and the 44 bytes the open adds to a bitmap's header ([bitmaps](format/records/0x0081-0x0082-bitmap.md)).
- **Bytes the save doesn't set** come from the [record buffer](#the-record-buffer).

## The record buffer

The save builds most records in one shared buffer (`0x531628`) and writes the bytes the record's length covers. A byte the save doesn't set keeps what the record before it in the buffer left there. Three records have such bytes:

- the password record [`0x0001`](format/records/0x0001-password.md) after its flag (offsets 4–143), which is the first record written and so holds what the save of the chart before it left;
- [`0x0FFD`](format/records/0x0ffd-global-info.md) offsets 26–29;
- a box's selection marker [`0x0088`](format/records/0x0088-selected.md), whose two bytes are the first two of the box record before it.

The records that use the buffer are `0x0001`–`0x0003`, `0x0022`, `0x0023`, `0x0025`, `0x0041`, `0x0042`, `0x0051`, `0x0055`, `0x0056`, `0x0060`, `0x0080`–`0x0085`, `0x0090`, `0x0093`, `0x0094`, `0x0097`, `0x009B`, `0x0D0A` and `0x0FFD`, and `0x0088` in a box. The other records are written from their own values.

## What needn't be right

The program ignores these on read, so a writer can put in whatever the program would:

- every `HH` word after a colour;
- [`0x0020`](format/records/0x0020-page-info.md) offsets 2–13, the box count and default number format;
- [`0x0042`](format/records/0x0042-group-layout.md) offset 10, the segment count;
- [`0x0FFD`](format/records/0x0ffd-global-info.md) offsets 0, 8, 10 and 22–29;
- [`0x0052`](format/records/0x0052-start-group-style.md) and the canvas-level `0x0023`;
- the footer's file offset.

The anchor x in `0x0022` (offset 36) is rewritten by the program with where the chart's stem ended up, so a chart saved by the program won't match a writer's guess byte for byte unless the writer [works the layout out](rendering/page.md).
