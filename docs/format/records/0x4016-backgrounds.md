# `0x4016` Backgrounds, `0x4020` Background, `0x00A1`–`0x00A4`

OrgPlus 4's fills: a solid colour, a gradient, a texture or a picture, stored once each in the canvas and referred to by key from the boxes, shapes and chart that use them.

| | `0x4016` Backgrounds | `0x4020` Background | `0x00A4` BackgroundLength | `0x00A3` BackgroundData | `0x00A1` BackgroundKey | `0x00A2` ChartBackgroundKey |
|---|---|---|---|---|---|---|
| Length | section | section | 4 | ≤ 65534 | 4 | 4 |
| Found in | `0x4003`, after the drawing shapes | `0x4016` | `0x4020`, first | `0x4020`, after `0x00A4` | `0x4007` after a box's `0x0051`; `0x400E` after a shape's `0x0084` | `0x4003`, after `0x0020` |
| C# | `OrganizationChartSubstream` | `OrganizationChartSubstream`, decoded by `Background.Read` | `BackgroundLengthRecord` | `BackgroundDataRecord` | `BackgroundKeyRecord` | `BackgroundKeyRecord` |

## Layout

```
0x4016  Backgrounds
    0x4020  Background                one for each background in use
        0x00A4  u32 length            of the data that follows, all chunks together
        0x00A3  data                  in chunks of at most 65534 bytes
        0x00A3  ...
    0x6020
    ...
0x6016
```

The data, joined, is the background's key and then the background as OrgPlus 4 saves it to an MFC archive (`CArchive`), little-endian:

| Offset | Type | Field | |
|---|---|---|---|
| 0 | u32 | **key** | What `0x00A1` and `0x00A2` refer to. OrgPlus 4 writes the background's address in memory, so keys differ from file to file. |
| 4 | u32 | version | 0 |
| 8 | u32 | **style** | 0 solid, 1 gradient, 2 texture, 3 picture |
| 12 | u32 | **box alignment** | 1: a gradient or picture spans each box it fills; 0: it spans the whole chart |
| 16 | COLORREF | **solid colour** | red, green, blue, then a byte that is `FF` for **transparent** |
| 20 | COLORREF | **gradient colour 1** | |
| 24 | COLORREF | **gradient colour 2** | |
| 28 | u32 | **gradient type** | how the colours were chosen: 0 one colour and a shade of it, 1 two colours, 2 a preset. 0 or 1 in the samples. It doesn't change the drawing. |
| 32 | u32 | **gradient style** | 0 top to bottom, 1 left to right, 2 and 3 diagonal, 4 from a corner, 5 from the centre |
| 36 | u32 | **gradient variant** | 0–3: see below |
| 40 | string | **texture file** | an MFC string: a byte length, or `FF` and a `u16` length; Windows-1252 |
| … | string | **picture file** | |
| … | u32 | **aspect ratio** | 0: a picture is stretched; anything else: it keeps its proportions. 0 or `0x2FE00000` in the samples. |
| … | COLORREF | **pattern colour** | around a picture that keeps its proportions |
| … | image | **picture** | |
| … | image | **texture** | |

An image is a `u32` that is 0 for none. Otherwise a `u32` format follows: 1 is a JPEG, a `u32` length and that many bytes of a JPEG file. OrgPlus 4 converts a picture or texture to JPEG when it saves it, so every sample's is 1. OrgPlus 5 also reads format 0, a BMP file.

The colours here are Windows `COLORREF`s (red, green, blue), not the format's usual red, blue, green ([conventions](../conventions.md)).

## What the values mean

A background fills a box, a shape or the chart. It is drawn across a **frame**: the box's own rectangle when the box alignment is 1, the whole chart when it is 0, so that every box shows its part of one gradient or picture. What is drawn is clipped to the box or shape.

- A **solid** background fills with its colour. With the transparent byte set it draws nothing, so the box or shape shows what is behind it: OrgPlus 4 calls the test `IsTransparent`. A transparent chart background is replaced by OrgPlus 4's stock background 0.
- A **gradient** runs from colour 1 to colour 2 across the frame, in the direction its style gives. The **variant** says how: with styles 0 and 1, variant 1 swaps the colours and from 2 they run out and back; with styles 2 and 3, from 2 the colours swap; with style 4 it picks the corner, 0 top left, 1 bottom left, 2 top right and 3 bottom right; with style 5 any variant but 0 swaps them.
- A **texture** is tiled across the whole chart, whatever the box alignment, starting at the chart's origin. On screen a tile is drawn no larger than half the frame's height.
- A **picture** is drawn once in the frame. With an aspect ratio of 0 it is stretched to fill it; otherwise it is scaled, larger or smaller, to fit inside it with its proportions kept, centred, and the rest of the frame is filled with the pattern colour. A picture with no image fills the frame with the pattern colour.
- The file names are where the image was on the machine that saved the chart; the image itself is in the record, so the file isn't needed.
- The **gradient type** matters only to OrgPlus 4's export to Office, which makes a one-colour gradient of type 0, shaded by a degree taken from colour 2; a two-colour gradient of type 1; and a preset gradient of type 2. OrgPlus 4 draws every type alike.

A box, shape or chart with no key record has no background of OrgPlus 4's, and is filled by the format's own records: a box's fill in [`0x0051`](0x0051-box.md), a shape's [`0x0084`](0x0084-fill.md) and the chart's [`0x0020`](0x0020-page-info.md).

## Reading

The 1995 build skips all of these: its canvas reader handles neither section and no reader handles the four records ([what each section reader handles](README.md#what-each-section-reader-handles)). A chart from OrgPlus 4 opens with the fills of the format's own records.

## Versions

| | OrgPlus 4 | OrgPlus 5 (inside its preview) | Org Plus for Windows 3.0, Microsoft's edition |
|---|---|---|---|
| writes them | yes | not in a preview: only when it saves a chart in OrgPlus 4's format | no |
| reads them | yes | yes: it turns each into a background of its own | no |

OrgPlus 5 reads a background a little differently. It makes a solid background transparent only when its colour is exactly `FF000000`, and white when the fourth byte is set with any other colour. When a texture or picture has no image, it fills with the pattern colour. When OrgPlus 5 writes them, it puts the key in a `0x00A3` of its own, writes chunks of up to `0xFF00` bytes, and follows `0x6016` with the chart's [reports](0x4022-reports.md).

## Evidence

- In OrgPlus 4's `Opw32.exe` the canvas writer (`0x47ADF2`) calls the backgrounds writer `0x480E54`, which runs over the table of backgrounds at `[0x563588]` (count at `[0x5634B8]`). For each entry in use it writes `0x4020`, `0x00A4` with the archive's length plus 4, then the key and the archive in `0x00A3` chunks of up to `0xFFFE` bytes.
- The archive is written by `BGSCache_PersistMem` in `Common.dll` (`0x10006920`, through the `CArchive` writer `0x10006510`); images by `0x10006270`, which calls `CommonBMPToJpeg`. The field names and offsets come from the background's getters (`BStyle`, `BoxAlign`, `SColor`, `GColor1`, `GColor2`, `GType`, `GStyle`, `Variant`, `TextureFile`, `PColor`, `PictureFile`, `AspectRatio`). `IsTransparent` (`0x10005E20`) is style 0 with the colour's fourth byte `FF`.
- The drawing routine (`0x10004F20`, `0x10001530`) switches on the style (jump table `0x10001884`): solid `0x100018B0`, `DrawTexture` `0x100035C0`, `DrawPicture` `0x10003B40`. For a gradient it takes the frame from the box alignment (`0x100015EE`) and switches on the gradient style (`0x10001894`): `DrawGradientOrtho` `0x10003170` (styles 0 and 1), `DrawGradientDiagonal` `0x10002B80` (2 and 3), `DrawGradientCorner` `0x100018F0` (4), `DrawGradientCenter` `0x10001E20` (5). The routines log their own names. None of them reads the gradient type. The variant swaps the colours through `0x100045F0`; `DrawGradientOrtho` mirrors from variant 2 (`0x1000322B`).
- Its two rectangles: OrgPlus 4's box filler (`Opw32.exe` `0x43B8DB`) passes the box's rectangle and the whole chart's (`0x4DA885`), and draws after selecting the box's shape as the clip region (`0x43BE5C`, call at `0x43BE9B`). The chart background passes the chart for both (`0x4DAF54`, `0x4DB04A`).
- Transparency: the solid fill (`0x100044D0`) draws nothing for a colour whose fourth byte is set. The box drawing (`0x43C599`) skips both of a box's fills when `IsTransparent` (`0x43C664`). A transparent chart background is replaced by stock background 0 (`0x4DADD2`–`0x4DADED`).
- A texture is a pattern brush filled across the chart (`CreatePatternBrush`, `FillRect` at `0x10003A8A`), shrunk to at most half the frame's height (`0x100037B9`–`0x100037F3`). A picture's frame comes from the box alignment (`0x10003B65`); with the aspect ratio 0 (`0x10003DE0`) it is one `StretchBlt` (`0x1000437E`), otherwise it is scaled by the larger of the two ratios and centred (`0x10003F82`, `0x10003FCB`) after the frame is filled with the pattern colour (`0x1000406E`–`0x1000409E`). OrgPlus 4's VML export (`Extensions.dll`) agrees: a texture is `type='tile'`, a picture `type='frame'` with `aspect='atmost'` when the aspect ratio isn't 0, and the gradient's variant gives its `focus` and, for style 4, its `focusposition`. Its Office export branches on the gradient type (`0x1005D184`).
- OrgPlus 5's `HCOpx5.dll` reads them at `0x1012B600`: `0x00A4` and `0x00A3` only inside `0x4020`, the key into a map (`0x1012A6C0`), and the archive through `CUocfBackground` (`0x10144750`, parser `0x10144940`, which reads format 0 as a BMP at `0x10144B75`). `0x00A1` (`0x1012486E`) and `0x00A2` (`0x101247DD`) look the key up and convert it with `CUocfBackground::GetBackground` (`0x10145260`). Its OrgPlus 4 writer (`0x1013CE70`) writes `0x4016` after `0x600E` (`0x10141D18`) and `0x4022` after it; previews are written by another path, without them.
- `0x00A1` is written after a box's `0x0051` (`0x47DE56`) and after a shape's `0x0084` (`0x47D061`, `0x47D1F0`); `0x00A2` after the canvas's `0x0020` (`0x47B374`).
- OrgPlus 4's 46 sample charts and styles hold 167 backgrounds (98 solid, 48 gradients, 19 textures, 2 pictures). Each reads to exactly its length, and every key refers to one of them: `test_orgplus4_backgrounds_are_stored_once_and_referred_to_by_key`, and `OrgPlus4_Charts_AreTheClassicFormat` in C#.
