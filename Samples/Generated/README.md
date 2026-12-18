# Generated samples

Charts written by Microsoft Organization Chart's own save code: the 1995 build of `ORGCHART.EXE` from `Samples/msoc2.exe`, run in the harness (`Harness/`). Each one starts from a sample in `Samples`, has one feature applied through the program's own menus, dialogs, mouse tools and clipboard, and is saved by the program.

`manifest.json` says how each file was made:
- `base`: the sample it started from;
- `tree` and `texts`: for some `Text` samples and the `Style/OrgPlus` ones, the tree `orgharness.trees` built in place of a base sample;
- `edits`: for `Arrow`, `Palette`, `Shape`, the `Text` samples made by edit, the `Style/OrgPlus` styles and the anchored and thin `Draw` shapes, the records added or changed in the sample before the program opened it, because no menu makes them;
- `commands`: the menu commands and mouse steps;
- `note`: what the steps did;
- `messages`: anything the program showed. The two `Connector/…Refused` files record a refused drag.

The program refuses to open `Picture/PasteLarge`, `Picture/PasteScaled` and `Picture/BoxMetafileLarge` again: it writes picture chunks of up to 65 000 bytes but reads their length as a signed 16-bit number (see [`0x0085`](../../docs/format/records/0x0085-picture-data.md)).

| Folder | What changes |
|---|---|
| `Style` | each layout style on the Styles menu; by edit, the Org Plus column styles 12, 16 and 22, which the menu greys out, and 16 under borderless and rounded boxes |
| `Shadow` | the eight box shadows |
| `Border` | the twelve border styles and three border line styles |
| `Lines` | line thickness and line style of the connecting lines |
| `Text` | text alignment, a box holding only an x; by edit, wrapping fields (in plain, rounded and octagonal boxes) and template lines of several fields |
| `View` | the zoom |
| `Colour` | every colour swatch, for text, box fill, border, line and background |
| `Font` | font faces, sizes and styles |
| `Structure` | subordinates, co-workers, managers, assistants and co-managers |
| `Draw` | straight and diagonal lines and rectangles, a rectangle and a line anchored to the box (by edit), and a diagonal line under 10 tall, drawn and by edit, both saved 10 tall |
| `Connector` | connectors between every pair of anchor sides |
| `Picture` | bitmaps of 1, 4, 8 and 24 bits pasted from the clipboard, including one stored in two chunks and one scaled down to fit; `PasteBitmap*` pasted as device bitmaps (`CF_BITMAP`), stored as `0x0081` and `0x0082`; picture shapes made larger by edits (`*Stretched`) and one stored after a rectangle (`AfterRectangle`); pictures in a box, built record by record (`BoxDib*`: each bit depth, run-length encoded, stored top row first, at its own size, centred and right-aligned) or pasted over one (`BoxMetafile*`, `BoxBitmap*`) |
| `Arrow` | arrowheads at the start, end or both ends of a drawn line and of a connector, and at the end of each with a line shadow |
| `Palette` | a chart palette whose first entry is then picked in the Color dialog for the box fill |
| `Shape` | rounded and octagonal boxes (`0x0053` offset 4, which Microsoft's edition has no command for), alone, in a chart, with every border style, shadow and the dotted border line, and an octagonal box holding only an x |

Unlike the other samples, these come from the same build as the open and save code the [format documentation](../../docs/format/README.md) describes. They begin with the banner record `0x0D0A` and write `0x0089` (DevMode).

To make them again:

```bash
cd Harness
.venv/bin/python -m orgharness.generate out/generated
```
