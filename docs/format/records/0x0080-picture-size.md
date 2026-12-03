# `0x0080` PictureSize

The size a picture is shown at, and how it is scaled. It closes a picture's records.

| | |
|---|---|
| Length | 40 |
| Found in | `0x4008` (field definitions and box text), `0x400E` |
| Status | program only |
| C# | `PictureSizeRecord` |

How it fits with the other picture records is in [Pictures](../pictures.md).

## Layout

| Offset | Type | Field | |
|---|---|---|---|
| 0 | u16 | cb | 40 |
| 2 | u32[2] | **displayed width, height** | View units. |
| 10 | u32[2] | width, height again | Ignored on read. |
| 18 | u32[2] | 0, 0 | 🟡 A crop offset. Ignored on read. |
| 26 | u32[2] | width, height again | Ignored on read. |
| 34 | u16 | **scale to fit area** | 1: the picture is scaled to the size at offset 2. 0: it is shown at full size. |
| 36 | u16 | **allow distortion** | 0: scaling keeps the picture's proportions. |
| 38 | u16 | alignment | 0 left, 1 centre, 2 right. |

The reader uses only the first size pair. 🟡 The repeated sizes are an original size and a current size, but Microsoft's edition always writes them equal.

These are the settings of the "Picture Sizing" dialog: Full size, Scale to fit area (with a height and a width), and Allow distortion.

## It means different things in different places

| Where | What the record does |
|---|---|
| a **picture shape** | Nothing, on read. The picture is drawn from the shape's [`0x0083`](0x0083-shape.md) rectangle, and a save rewrites this record from that rectangle. Scale to fit is always 1, alignment 0, and allow distortion is the shape's flag. |
| a picture in **box text** | The picture is drawn at exactly the width and height at offset 2, and the box grows to fit. Scale to fit, distortion and alignment make no difference. |
| a **field definition** | On save the program gives a Picture field's definition its own `0x0080`, 50 × 50. |

In box text the record is accepted only on a Picture field with no text. Anywhere else: "File has a bad data record format."

## The Picture Sizing dialog

Double-clicking a picture shape opens it. It shows the size in inches, at 144 view units to the inch. With Allow distortion off, changing one dimension changes the other to keep the proportions.

When the size is changed:

- the picture is drawn at that size;
- the shape's `0x0083` rectangle becomes the picture plus 4 on each side;
- all three size pairs here become the picture plus 20. A 2 × 1 inch picture gives 308 × 164.

## Versions

🟡 Offset 18 is probably a crop offset that other editions use. In Microsoft's edition it is always 0, whatever the dialog is given, and a non-zero value in a box picture neither changes the drawing nor survives a save.

## Evidence

- The dialog is `PICTSIZE`.
- For a picture shape, changing offsets 2–9, 34 or 36 changed neither the drawing nor the saved values.
- For a box picture, measured with 84 × 52, 200 × 100, 200 × 200 and 300 × 100.
