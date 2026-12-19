# Writing a file

What a writer has to get right for Microsoft Organization Chart to open its file and leave it unchanged.

This page gathers the rules a writer needs, which are otherwise spread across the format pages. The C# library writes a chart's records back as they are ([writing a file](library.md#writing-a-file)): it keeps a file it read byte for byte, but it doesn't check these rules for records that were changed or added. The Python harness also writes files (`orgharness.trees` builds a chart record by record, and `orgharness.mutate` edits one).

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
| write a same-side connector that runs inward | the program never does, and refuses to draw one |

## Text

- End every string with a NUL.
- Keep a field's text and its style runs under 29 000 bytes.
- Every box, title part and text box needs its own alignment property, because the canvas default's value [isn't a real alignment](format/records/0x0061-text-style.md#the-alignment-default).
- The chart's name format goes in the canvas default text style; every other style section carries property `0x08` as 0 ([name formats](format/name-formats.md#where-the-format-is-kept)).

## What needn't be right

The program ignores these on read, so a writer can put in whatever the program would:

- every `HH` word after a colour;
- [`0x0020`](format/records/0x0020-page-info.md) offsets 2–13, the box count and default number format;
- [`0x0042`](format/records/0x0042-group-layout.md) offset 10, the segment count;
- [`0x0FFD`](format/records/0x0ffd-global-info.md) offsets 0, 8, 10 and 22–29;
- [`0x0052`](format/records/0x0052-start-group-style.md) and the canvas-level `0x0023`;
- the footer's file offset.

The anchor x in `0x0022` (offset 36) is rewritten by the program with where the chart's stem ended up, so a chart saved by the program won't match a writer's guess byte for byte unless the writer [works the layout out](rendering/page.md).
