# Advice for readers

What catches a reader out, and where it can be more forgiving than the original program.

## Things that aren't errors

**Leftover data.** The program builds many records in one shared scratch buffer and doesn't clear it. Any field it doesn't set keeps old bytes:

- [`0x0001`](records/0x0001-password.md) holds the banner text when a banner was written;
- [`0x0FFD`](records/0x0ffd-global-info.md) bytes 26–29 hold "r Bl" in the style file;
- a box's [`0x0088`](records/0x0088-selected.md) holds `0x24`;
- `PurpleBackground.opx` has garbage [font names](records/0x0025-0x009c-fonts.md);
- a group's [line segments](org.md#moving-lines) grown by the program keep old pen bytes, so an imported chart can have a line record no box set.

Don't treat non-zero reserved bytes as errors, and don't assume strings are printable.

**Slack bytes** between the root section and the footer ([the container](container.md#slack-bytes)). Skip them, but include them in the checksums.

**Unknown records and records in unexpected places.** The program skips them ([the container](container.md#unknown-records)). A file can hold records from other editions, such as [`0x1000`](records/0x1000-preserved.md).

**Short records.** The program doesn't check a record's length, so a reader that wants to open everything the program opens shouldn't either.

## Things that are easy to get wrong

**A missing record means "the default", not "none".** Several records are written for an object only when they differ from the canvas defaults ([defaults](structure.md#defaults)). Start each object from the defaults.

**Two colour byte orders.** Most colours are red, blue, green; text colours are red, green, blue ([colours](conventions.md#colours)).

**Names are stored as typed.** Apply the [name format](name-formats.md) before showing a Name field.

**A box's `0x0054` sets its group's spacing** ([BoxLayout](records/0x0054-box-layout.md#a-boxs-record-sets-its-groups-spacing)).

**Silent positions.** An assistant group's last box is an invisible one that is stored; a co-manager group has one that isn't ([silent positions](structure.md#silent-positions)).

**An assistant style on an ordinary group** is never written, and the program lays it out wrongly or refuses it ([layout styles](layout-styles.md#an-assistant-style-on-an-ordinary-group)).

**The picture chunk length is unsigned** in what the program writes, though the program reads it as signed ([`0x0085`](records/0x0085-picture-data.md#the-length-is-read-as-signed)).

**Fields that don't round-trip.** A field marked "ignored on read", and the records the program writes but never reads ([the list](records/README.md#what-each-section-reader-handles)), can't be relied on to survive a trip through the program.

**Boxes use the master template.** The 1995 build lays every box of its own charts out with template 0, whatever template the box names ([text](../rendering/text.md#which-lines-a-box-has)).

**A template with no end reads on.** The program reads a template's opcodes up to the record's length counted from after its 10-byte header, so a program with no `00` runs into whatever an earlier, longer record left in its read buffer ([`0x0023`](records/0x0023-box-template.md#compiling)).

**The page isn't in the file.** The paper size and orientation in the file don't decide the layout ([the page](../rendering/page.md)).

## What the original program refuses

A reader of our own can be more lenient about any of these. A [writer](../writing.md) has to satisfy all of them.

| Check | Message |
|---|---|
| a bad signature or checksum | "File appears to be damaged (Bad CRC)." |
| a password | "A password is required to open this file…" |
| a [`0x0003`](records/0x0002-0x0003-version.md) version above 1001 | "…cannot open files with this version of OPX." |
| a record longer than `0xFFFE` bytes | "…does not support OPX opcodes with lengths greater than 64K" |
| a missing or zero VIEWUNITS | "No valid VIEWUNITS found." |
| a character set other than 0 or 1 | "…does not support the character set used by this file." |
| a layout direction other than top to bottom | "…can only import charts that are formatted from top to bottom." |
| a [required part](structure.md#what-a-reader-must-find) missing, or a group, box, connector or shape record out of place | various |
| a silent position where one isn't allowed | "Illegal silent position found in file." |
| picture records out of order | "File has a bad bitmap data format." |
| a picture chunk of 32 768 bytes or more | "Unable to open file" |
| a rectangle or straight line under 10 units | none: the open fails |
| an anchor that names a missing group or box | "Unable to open file…", or the peer-group message |
| a chart that lays out too large | "This chart exceeds the maximum size allowed and cannot be opened." |
| a box template the program crashes compiling ([`0x0023`](records/0x0023-box-template.md#the-copy-without-picture-fields)) | none: the program crashes |

A file edited after it was saved keeps its old checksums, so the program refuses it.

### Maximum chart size

The program refuses a chart that lays out larger than about **20 × 15 inches**: 2880 × 2160 view units.

- A row 2878 units wide opens; one of 3066 doesn't.
- A chart reaching 2159 units below its top opens; one unit more doesn't, at any depth.

The sizes are measured on the drawn outlines. The row layout makes both tests: on each group's rectangle once the group is laid out, and on a row's width so far as it places the row's boxes, so a row stops as soon as its boxes pass 2880.

A short record can trip this. A 3-byte [`0x0042`](records/0x0042-group-layout.md), say, has its missing bytes read from the buffer as large distances. A reader of files from other editions shouldn't assume the limit holds.

## Files from other editions

The original program rewrites a chart from another Org Plus edition as it opens it ([versions](versions.md#opening-a-chart-from-another-edition)). A reader of our own doesn't have to: the records mean what the record pages say whatever the writer id. But the layout rules in [rendering](../rendering/README.md) were measured on Microsoft's edition, and cover only its eight layout styles.
