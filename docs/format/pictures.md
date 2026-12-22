# Pictures

A picture can be a drawing shape of its own, or sit in a box's text. Four records carry one. No sample from the later build has a picture; everything here comes from the program and from `Samples/Generated/Picture`.

## The records

A picture is stored in one of two ways, then closed by a size record:

```
either   0x0081 BitmapHeader, 0x0082 BitmapData*     a bitmap with a palette
or       0x0085 PictureData*                         plain data chunks
then     0x0080 PictureSize
```

| Record | Holds |
|---|---|
| [`0x0081`, `0x0082`](records/0x0081-0x0082-bitmap.md) | a bitmap pasted as `CF_BITMAP`: a header with a palette, then pixel rows in chunks of about 20 000 bytes |
| [`0x0085`](records/0x0085-picture-data.md) | anything else, in chunks of up to 65 000 bytes |
| [`0x0080`](records/0x0080-picture-size.md) | the size it is shown at and how it is scaled |

The order is fixed. A `0x0081` must be followed by its `0x0082`s, and each `0x0085` must follow the one before, or the file is refused: "File has a bad bitmap data format."

## Where pictures come from

| Source | Checked by | Stored as |
|---|---|---|
| a Windows bitmap file (`.BMP`) | the `BM` signature | `0x0081` / `0x0082` |
| an Aldus placeable metafile (`.WMF`) | the signature `0x9AC6CDD7` | `0x0085` chunks |
| a bitmap on the clipboard (`CF_DIB`) | – | `0x0085` chunks of kind 0 |
| a device bitmap on the clipboard (`CF_BITMAP`), with no `CF_DIB` | – | `0x0081` / `0x0082` |
| a metafile on the clipboard (`CF_METAFILEPICT`), pasted over a picture in a box | – | one `0x0085` of kind 1 |

The program has the code for the two files, but nothing in it uses that code: a picture gets into a chart only from the clipboard.

Edit > Paste on the chart takes `CF_DIB`, else `CF_BITMAP` with `CF_PALETTE`, and makes a picture shape. It never reads `CF_METAFILEPICT`. With only a metafile on the clipboard it pastes nothing and says "You must first select a single box." A metafile can be pasted only over a picture in a box ([below](#pasting-over-a-picture-in-a-box)).

The bitmap loader reads the `BITMAPINFOHEADER`, refuses an image wider or taller than 32 767 pixels, and accepts 1-, 4-, 8- and 24-bit images.

## A picture shape

A drawing shape of [type 6 or 8](records/0x0083-shape.md#shape-type):

```
0x0083  Shape              type 6 or 8
0x0053  Border
0x0092  Shadow
picture records
[0x0097 Anchor]
[0x0088 Selected]
```

### What pasting a bitmap makes

Edit > Paste, with a bitmap on the clipboard and nothing selected, makes a picture shape:

- `0x0083` of type 8, then a `0x0053` with border style 0 and a `0x0092`;
- `0x0085` chunks of kind 0 holding the clipboard's packed bitmap exactly: the `BITMAPINFOHEADER`, the colour table and the pixel rows. In each, offset 0 is 1 and the rectangle at offset 8 is zero; the first chunk's offset 4 is the number of chunks;
- `0x0080` with scale to fit area 1, allow distortion 0 and alignment 0.

**Size.** One pixel becomes one view unit, whatever resolution the bitmap declares. A picture larger than 720 × 576 view units (5 × 4 inches) is scaled down to fit, keeping its proportions. The shape's rectangle is the picture plus 8 each way, and the sizes in `0x0080` are the picture plus 20.

**The program can't always reopen it.** A packed bitmap of 32 768 bytes or more is written as one chunk the reader then refuses ([why](records/0x0085-picture-data.md#the-length-is-read-as-signed)).

### What pasting a device bitmap makes

When the clipboard has `CF_BITMAP` but neither `CF_DIB` nor `CF_METAFILEPICT`, Paste takes the bitmap, and `CF_PALETTE` if there is one, and makes:

- `0x0083` of **type 6**, then a `0x0053` and a `0x0092` as for type 8;
- a [`0x0081` and its `0x0082`s](records/0x0081-0x0082-bitmap.md#a-pasted-bitmap), as a `.BMP` import is stored. The program turns the bitmap into a DIB of the bitmap's own depth, 1, 4 or 8 bits, or 24 bits for any other depth, with `GetDIBits`. It selects and realises `CF_PALETTE` first, so an 8-bit bitmap's colour table is that palette;
- `0x0080` as for type 8.

The size follows the same rule as a pasted `CF_DIB`. The program reopens what it writes, however large: its chunks hold about 20 000 bytes each.

## A picture in a box

Microsoft's edition can't put a picture in a box: Paste is greyed out while a box is selected. But it reads one and draws it. The file needs:

1. a [field definition](records/0x0010-0x0012-field-definitions.md) of kind 4 (Picture);
2. in the box's text section, that field's `0x0011`, then the `0x0085` chunks and a `0x0080`, with **no `0x0060`**.

Every box's copy of a Picture field must lack text, or the file is refused.

The picture is drawn at the size in its `0x0080`, aligned in the field by its offset `0x26`, and the box grows to fit it ([drawing](../rendering/drawing.md#pictures-in-boxes)). A picture in a title part is skipped when the chart is read.

### Pasting over a picture in a box

A picture in a box can be replaced. Click the box, click its first line to edit its text, then click the picture to select it. Edit > Paste then takes the first of these that the clipboard has:

| Clipboard | Stored as |
|---|---|
| `CF_METAFILEPICT` | one `0x0085` of kind 1 |
| `CF_DIB` | `0x0085` chunks of kind 0, the packed bitmap as for a picture shape |
| `CF_BITMAP`, with `CF_PALETTE` if there is one | `0x0081` and its `0x0082`s, as for a [pasted device bitmap](#what-pasting-a-device-bitmap-makes) |

Paste is enabled only when the clipboard has `CF_DIB`, `CF_BITMAP` or one of the program's own formats ([marker formats](clipboard.md#marker-formats)). A metafile alone leaves it greyed, so a metafile is pasted only when a bitmap comes with it, as drawing programs offer both.

For a metafile:

- The `0x0085` data is the metafile's bits as `GetMetaFileBitsEx` gives them: the `METAHEADER`, then the records. They are cut into chunks of up to 65 000 bytes like any `0x0085` data, and a chunk of 32 768 bytes or more can't be reopened ([why](records/0x0085-picture-data.md#the-length-is-read-as-signed)).
- The rectangle at offset 8 is 0, 0, *xExt* × 144 ÷ 2540, *yExt* × 144 ÷ 2540, truncated. The `METAFILEPICT` extents are read as 0.01 mm whatever its mapping mode says. An extent of 0 or less, which means the metafile has no size, gives 50.

Whatever the clipboard held, the new picture is scaled to fit inside the old picture's shown size, keeping its own proportions, and the result, truncated, is written to both size pairs of the `0x0080`. A 2:1 picture pasted over one shown at 200 × 100 is shown at 200 × 100; a 1:1 picture is shown at 100 × 100. A small picture is scaled up.

A separate record, [`0x0087` PictureBox](records/0x0087-picture-box.md), marks a box that is laid out with its template's copy without picture fields.

## Drawing

A picture shape is drawn over its rectangle less an inset of 4, and a picture in a box at its shown size inside a frame. A metafile is drawn on screen but not printed. See [shape pictures](../rendering/shapes.md#pictures) and [pictures in boxes](../rendering/drawing.md#pictures-in-boxes).

## Versions

| | Microsoft's edition | Org Plus |
|---|---|---|
| picture shapes | by pasting a bitmap | supported |
| pictures in boxes | read and drawn; no way to make one, but one can be replaced by pasting a metafile or bitmap over it | `_PGShowPic` |
| picture fields in another edition's chart | dropped on open: "Exclude pictures in boxes" | supported |

**Org Plus for Windows 3.0** imports a picture file (File > Import Picture...) through IMAGEMAN, a library with a driver for each format (`IMG*.DIL`, found in the current directory, its own and the `PATH`; its disc has only `IMGBMP.DIL`). A `.BMP` becomes a picture shape stored as the 1995 build stores a pasted bitmap, not as it stores a `.BMP`:

- `0x0083` of type 8, `0x0053`, `0x0092`, then `0x0085` chunks of kind 0, `0x0080` and `0x0088`;
- the chunks hold the file less its 14-byte `BITMAPFILEHEADER`, with `biSizeImage` set to 0: the `BITMAPINFOHEADER`, the colour table and the rows, unscaled, in chunks of up to 65 000 bytes. The 1995 build opens such a chart, and refuses one with a chunk of 32 768 bytes or more as it refuses its own;
- the size follows the same rule as a paste (one pixel one view unit, the shape the picture plus 8, `0x0080` the picture plus 20), but a larger picture is scaled to fit **720 × 720** view units (5 × 5 inches), keeping its proportions.

## Evidence

- The `.BMP` importer is at `0x461A24`. The `.WMF` reader is at `0x44A49C`, called only by `0x4CE1C1`. Nothing calls, jumps to, points at or exports `0x461A24` or `0x4CE1C1`: `test_nothing_uses_the_picture_file_importers`.
- `Samples/Generated/Picture` has pasted bitmaps of 1, 4, 8 and 24 bits, one large enough for two chunks and one the program scales down. `PasteBitmap1`, `PasteBitmap8`, `PasteBitmap24` and `PasteBitmapLarge` were pasted as `CF_BITMAP`, with the harness's `GetDIBits` giving the bitmap's pixels.
- The Edit menu's update asks `IsClipboardFormatAvailable` for `CF_TEXT` (on the chart only), `CF_BITMAP`, `CF_DIB` and the three marker formats, and never for `CF_METAFILEPICT`. In the harness, a metafile put on the clipboard alone leaves Paste greyed both on the chart and over a picture.
- Edit > Paste (command 205) on the chart goes to `0x44B05E`, which pastes a picture with `0x46271C`. That asks for the program's own format, then `CF_DIB` (8), then `CF_BITMAP` (2) and `CF_PALETTE` (9), and never for `CF_METAFILEPICT` (3). `0x460080` turns a bitmap and palette into the DIB. `test_paste_takes_cf_dib_before_cf_bitmap` pastes with both `CF_DIB` and `CF_BITMAP` on the clipboard and gets type 8 with `0x0085`; `test_chart_paste_ignores_a_metafile` pastes a metafile alone and gets no shape, and a metafile with `CF_DIB` or `CF_BITMAP` and gets the bitmap.
- Pasting over a picture in a box: command 205 goes to `0x4F61FC`, which, with no text control open, calls `0x4F6170`, then `0x4CE5DA`, the picture command handler of the box's edit session. The session is the document's `+0xE6`; its `+0x44` is 2 while a picture is selected, and the selected object's type (1 for a picture) is checked before the paste. `0x4CE5DA` calls the clipboard reader `0x4CDEF7`, which asks for `CF_METAFILEPICT` and `CF_DIB` and takes `CF_BITMAP` and `CF_PALETTE` only when neither is there. `0x4CDD43` reads the metafile: `GetClipboardData(3)`, the rectangle from the extents, `CopyMetaFileA` and `GetMetaFileBitsEx`. Class `0x6D` is the metafile, `0x6E` the packed bitmap.
- `Samples/Generated/Picture/BoxMetafile`, `BoxMetafileUnsized` and `BoxMetafileLarge` paste a 1 × 0.5 inch metafile, one with extents −2540 × −1270, and a 56 044-byte one over a picture shown at 200 × 100, built by `orgharness.generate.box_picture`. `test_a_pasted_metafile_is_kind_1` checks the rectangle for anisotropic extents 2540 × 1270 (144 × 72), isotropic −2540 × −1270 (50 × 50), `MM_TEXT` 200 × 100 (11 × 5, so the mapping mode is ignored) and 254 × 127 (14 × 7), and the shown size: 200 × 100, 100 × 100, 200 × 90 and 200 × 100. Pasted over pictures shown at 100 × 50 and 400 × 300, a 2:1 metafile is shown at 100 × 50 and 400 × 200; a 1:3 one over 200 × 100 at 33 × 100. `test_box_paste_takes_a_metafile_first` pastes each clipboard format and mix.
- Metafiles of 31 964, 32 020 and 32 762 bytes reopen; one of 32 776 bytes is refused: "You have exceeded MSO's maximum number of characters per box (32,000)." One of 70 044 bytes is saved as chunks of 65 000 and 5 044 bytes.
- A picture is a program object of class `0x6A` or `0x6C` (a bitmap with a palette) or of class `0x6D` or `0x6E` (plain data).
- Org Plus for Windows 3.0, run with its DLLs (`orgharness.opw`, `OrgPlus.import_picture`): `test_org_plus_3_imports_a_bitmap_as_a_packed_dib` imports 40 × 20 bitmaps of 1, 4, 8 and 24 bits into `SAMPLE3.OPX` (shape 48 × 28, `0x0080` 60 × 40); `test_org_plus_3_fits_an_imported_picture_in_five_inches_square` imports 800 × 100 (shown 720 × 90) and 300 × 1000 (216 × 720, a 301 064-byte DIB in five chunks). The 1995 build opened the 336 × 110 `ORGPLUSW.BMP` imported this way and saved the same six records.
