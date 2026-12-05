# Text

How text is measured and drawn. Box sizes follow from text sizes, so a renderer has to reproduce the program's numbers exactly.

## Fonts

The program asks Windows GDI for a font with `CreateFont` and a height of −2 × the point size. So the em is twice the point size in view units.

It measures text with GDI, and a renderer has to produce GDI's numbers from the font file:

| Measure | From the TrueType file |
|---|---|
| ascent | `usWinAscent × em / unitsPerEm`, rounded to the nearest integer, halves to even |
| descent | `usWinDescent × em / unitsPerEm`, rounded the same way, on its own |
| cell height (`tmHeight`) | ascent + descent |
| a character's width | its advance width × em / unitsPerEm, rounded |
| a string's width | the sum of its characters' widths |

Characters are looked up by their Windows-1252 byte.

The cell height is 31 for 14 point Arial, 16 at 6 points and 163 at 72.

### Faces

A face name from the [font table](../format/records/0x0025-0x009c-fonts.md) is matched against the installed fonts.

- **A face that isn't installed** is replaced when the file is read: by the last family the system lists that isn't a symbol font. Which face that is depends on the machine. With the harness's alphabetical list it is Verdana; with the list reversed, Arial; without Verdana, Trebuchet MS.
- Beyond that, GDI turns a proportional face it doesn't have into Arial, and a fixed-pitch one (Courier, Fixedsys, Terminal) into Courier New.
- Bold and italic pick the matching font file, falling back to the regular one.

The harness, and the C# renderer on macOS, use the TrueType files in `/System/Library/Fonts/Supplemental`, which are the Microsoft core fonts.

## A line of text

A line in a box is as tall as the cell height of its tallest font, plus 2. That is 33 for 14 point Arial, so one to four lines are 33, 66, 99 and 132 tall.

The baseline is the tallest font's ascent below the line's top.

## Which lines a box has

The box's [template](../format/records/0x0023-box-template.md) decides. Each `06` opcode ends a line and each `01` places a field on it.

- A field flagged hidden (`09`) isn't shown, and a row whose fields are all hidden takes no space.
- Without wrapping, an empty field takes no height.
- **Trailing spaces** are dropped from a field that doesn't wrap, for its width and when it is drawn: "Box " makes the same box as "Box", and only "Box" is drawn. Leading spaces, spaces between words and a trailing tab are kept. A field of nothing but spaces still counts as text.
- **The lines come from the master template** (id 0), whatever the box's own template says. A box's own template lists only its non-empty fields. A chart without a master uses the box's own.

### Several fields on a line

A line with *n* fields splits the text width into *n* equal shares, 1 apart: (width − (*n* − 1)) ÷ *n*. Each field is aligned within its own share.

For the box's width, such a line counts as *n* × its widest field + *n* − 1.

So "Name" and "Title" alone on a line make a box 151 + 16 wide, with "Title" centred in the right half. Two short fields in a box made wide by another line sit in its two halves.

## Name formats

A Name field's text is passed through its [name format](../format/name-formats.md) before it is measured. The program measures and draws the formatted name, not the stored one.

## Style runs

A field's formatting can change part-way through ([text styles](../format/records/0x0061-text-style.md#reading-runs)). The field is measured and drawn piece by piece: each piece in its run's style, the next starting where the last ends, all on one baseline.

`Connectors/Co6.opx` draws "Other Co" in the field's font and "-Worker" in font 1 straight after it.

## Field labels

When text-style property `0x05` is set, the field definition's label and ": " are drawn at the left inset. The value is aligned in the rest of the line, and the box widens to the widest label plus value.

## Wrapping

Text-style property `0x06` is set on the field. Each field's own style section overrides the canvas default, and the samples' fields have it off.

- **Natural width.** A wrapping field adds only its **widest word** to the box's natural width, counted with the space after it, or one more for the field's last word. "wraps x" gives "wraps " (83); "x wraps" gives 75 + 1.
- **Then it wraps.** The text is word-wrapped to the box's final width, after the level's widths are [shared](box-size.md#shared-sizes).
- **Breaks.** The line breaks fit the words without a trailing space: "with a" (74) stays on one line in a width of 79.
- **Empty fields.** An empty wrapping field still takes a line's height.

So the same text wraps differently by its neighbours. A box alone at its level wraps one word per line. Beside a 180-wide sibling it wraps "The quick / brown fox / jumps". Beside a wide sibling it fits on one line.

Wrapping in a rounded or octagonal box has [further rules](box-size.md#wrapping-in-a-shaped-box).

## Text shadows

Text-style properties `0x0A`–`0x0E`. Unlike a box's shadow, a text shadow **changes the box's size**.

With (*h*, *v*) the horizontal and vertical offsets:

| Type code | Adds to the width | Adds to each line's height | Moves the text down |
|---|---|---|---|
| 1 drop, 2 block | *h*, if positive | \|*v*\| | by \|*v*\|, only when *v* is negative |
| 7, 8 (3D) | \|*h*\| | 2 × \|*v*\| | by \|*v*\| |

The text keeps its x: a centred line is centred in the wider box.

**Drawing.** The shadow's copies are drawn before the text. With *n* the larger of |*h*| and |*v*|, and each step's offsets truncated:

| Type code | Copies |
|---|---|
| 1 drop | one, at (*h*, *v*), in the shadow colour (property `0x0A`) |
| 2 block | *n*, copy *k* at *k*/*n* of the offsets |
| 7 | *n* stepped towards the offsets in the shadow colour, then *n* stepped away in the second colour (property `0x0B`) |
| 8 | as 7, the other way round |

## Drawing text

**Position.** The first line's top is the box's rectangle top plus the top inset. So for a box whose outline starts at 86, the first baseline is at 87 + 8 + 25 = 120.

**Alignment.** Each line is aligned between the insets as its first field's property `0x07` says: 1 centre, 2 right, anything else left. Centring takes the floor: "Name" (75 wide) in a 154-wide box starts at its left + 8 + ⌊(138 − 75) / 2⌋.

**The call.** Text is drawn with `SetTextAlign` 24 (baseline, left) at the computed x. The font is created with:

- the chart's face name, which Windows substitutes if it doesn't have it;
- a height of −2 × the point size;
- weight 700 for bold, otherwise 400;
- the italic and underline flags;
- the text colour (property `0x03`).

A line of one field is drawn as one string, its style runs one after another.

## Evidence

- Measured on all the row-style charts in the goldens.
- Wrapping: 13 texts and 7 trees. The insets and lines from the master template: a two-line box drawn with insets of 4 when the master's were 4 and its own template's left was 8 (`s_m4` in the harness experiments).
- Several fields on a line: `Samples/Generated/Text/TwoFieldsOnALine`, `ThreeFieldsOnALine`, `FieldsSpread`. Wrapping fields and multi-field lines are made by edit, since no menu sets them in Microsoft's edition.
- Trailing spaces: boxes named "Box ", "Bo x  ", "Box  " over "VP ", "Box two  ", " A " and "   ", and text-list boxes "List  " and "B ": the program draws "Box" and "Bo x", and sizes each box as without its trailing spaces; "  Box", "Box\t" and "A  B" keep theirs (`test_a_fields_trailing_spaces_dont_count`; sample `Generated/Text/TrailingSpaces`).
- Text shadows: measured with offsets (1, 1), (2, 2), (3, 1) and (−2, −2) on a two-line box for size, and with (2, 2), (3, 1), (−2, −2), (1, 3), (0, −4) and (2, −2) of every kind for drawing.
- The missing-face substitution was measured on `Plus/Level2`, whose stored face name is garbage.
