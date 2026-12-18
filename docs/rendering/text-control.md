# The text control

The program lays out every piece of text in a text control of its own: each field of a box, and each part of the chart's title. The box measure hands the control a text object, the control breaks the text into lines in its width, and the measure reads the object back with its lines placed and measured. The name formatter and the label measure work through the same control. The C# `TextControl` does what the control does, message for message.

## The text object

A text object is a header of 20 integers, then its lines (`0x30` bytes each), its runs (`0x50` bytes each) and its characters, padded to an even length. A picture's object, and one of kind 2, has data of its own after them.

| Offset | Field |
|---|---|
| `+0x00` | kind: 0 text, 1 a picture, 2 ❓ |
| `+0x04` | the size of the data after the text: `0x28` for a picture, `0x20` for kind 2, else 0 |
| `+0x08` | where that data starts, after the header |
| `+0x0C` | the object's size |
| `+0x10`, `+0x14`, `+0x18` | how many runs, lines and characters it has |
| `+0x1C` | alignment: 0 left, 2 right, 6 centred |
| `+0x20` | flags: 2 the text wraps, 4 it doesn't |
| `+0x24`, `+0x28` | its width and height |
| `+0x2C`–`+0x38` | the margins: left, top, right, bottom |
| `+0x3C` | the width it was laid out in, less the margins; −1 to have it laid out again |
| `+0x40` | its widest word, at most 30,000 |
| `+0x44` | ❓ an object with another value has its fonts made again |
| `+0x48` | the field the measure keeps it as, put through a name format, or −1 |
| `+0x4C` | its name format, 1 to 28, or 0 |

**A line** holds its ascent and height, where it starts across (after its alignment) and down, its width with and without the spaces after its last word, the run it starts in, its first character, how many characters it has before its last break, and how many in all.

**A run** holds its face (an index into the document's fonts), size in points, style (1 bold, 2 italic, 4 underline) and colour; its font's ascent, height and average width; its first character and length; the program's handles of its two fonts (0 until it has them); and its text shadow: the kind, its colours and its offsets across and down.

## Making the control

The sizing driver makes a control for each sizing. Its window is 8,888 wide and 8 high, and the control takes that as its width and limit. It holds one empty run in the document's text format, with the document's alignment, no insets, flags or name format, and its fonts are fetched. In every chart recorded that format is font 0 at 14 points, plain, black, with no shadow, and left-aligned: a document the program makes sets it, and opening a chart doesn't change it. The driver then sets the width and the limit to 32,000 and reads the empty text back. With its kind and the size it gives to data cleared, that text is the blank a box's missing field starts from ([box size](box-size.md)).

## Messages

| Message | What it does |
|---|---|
| `0x46A` | sets the alignment |
| `0x472` | sets the width (the low half of *lparam*) and a limit (the high half) |
| `0x470` | takes a text object and lays it out |
| `0x471` | gives the text back: with *wparam* `0x400` as a whole object, otherwise the selection |
| `0x478` | selects from the low half of *lparam* to the high half |
| `0x47B` | inserts an object (*wparam* `0x201`) or a string (`0x1201`) at the selection |
| `0x47A` | deletes the selection |

The box measure sends `0x470` and `0x471`, and `0x472` first only when it wraps a field again, in the room its row gave it, with a limit of 32,000. The control keeps the width it was given last ([a slip](box-size.md#slips-the-program-makes)). The title's layout sends `0x46A`, `0x472`, `0x470` and `0x471`. The name formatter edits the text with `0x478`, `0x471`, `0x47B` and `0x47A` ([name formats](../format/name-formats.md#how-the-program-rebuilds-a-name)).

## Taking a text

For each run that has no fonts yet, the control makes two:

- its font, as text is measured everywhere ([fonts](text.md#fonts)): the face, a height of −2 × the size, bold, italic and underline from the style. The run's ascent, height and average width are that font's, the height 2 more. The control measures with this font;
- a second font, as wide as the first's average character: at the first's cell height in points, or at the run's size when the size is less than 2 above that, which it is for every face the harness has. Its ascent is kept. ❓ What the control draws with it.

A text shadow adds to the run's height and ascent as it adds to a line's ([text shadows](text.md#text-shadows)).

Then neighbouring runs of one format are merged, and an empty last run is dropped. The control takes the text, its alignment, flags and name format, and lays it out.

## Laying out the lines

The text is laid out in the control's width less its left and right margins. It wraps only when flag 2 is set and flag 4 isn't.

- The text is taken word by word, across runs. A line breaks after the last word that fits; the spaces after a word stay on its line, and don't count towards the fit.
- A carriage return ends a line. A text that ends with one, and an empty text, end with an empty line. After 1,000 lines the rest of the text is left off.
- **A word too long for a line of its own** is broken where the room runs out. It keeps each character whose middle is inside the room, so its last character can stand out past the edge by up to half its width; it gives that character back when the piece is wider than the whole width. A line takes at least one character, except at a negative width (a title part narrower than its insets), where the program takes none and wraps for ever, so it can't open the chart. The C# reader takes one character a line there.
- **A long stretch without a break** is cut to the width's worth of average characters and ten more when its length times the average width is more than a limit: 1,000 for widths up to 1,000, twice the width up to 7,999, and 16,000 above.
- A line is as tall as its tallest run, and its ascent is that run's.
- Each line is aligned in the width by its width without the trailing spaces: a right-aligned line is moved across by the room left, a centred one by half of it, and none goes left of the margin.

## Reading it back

- **Width**: the widest line's, without its trailing spaces. A text of one line and one run with a drop or block shadow is wider by the shadow's offset across, when it falls to the right for left and centred text and to the left for right-aligned text; a 3D shadow widens it by the offset either way.
- **Height**: from the first line's top to the last line's bottom.
- **Widest word**: each word measured with the spaces after it, in its runs' fonts; the last word is measured to the text's end, and one more is added ([a slip](#slips-the-program-makes)). The box measure gives a wrapping field this width ([wrapping](text.md#wrapping)).
- The last run is given the rest of the text.
- **Size**: the control gives back no object larger than 32,767 bytes. A text of many short lines can pass that: each line takes `0x30` bytes, so 10,000 one-letter words at 1 point, wrapped about 27 to a line, would need 384 lines and the text's own 20,000 bytes. What the measure does then is in [the box's size](box-size.md#how-the-program-sizes-boxes).

## Field labels

A field with its label shown is measured with the label of the document's field and ": " after it, in the font of the text's first run, with the run's shadow offset across added once for a drop or block shadow and twice for a 3D one. The program measures it in the layout's own device context, not the control's.

## Slips the program makes

- **The last word is one wider.** The widest word adds the result of `GetTextExtentPointA`, which is 1, to the last word's width, where it means to add the word's width alone. So "x wraps" is 75 + 1 wide.

## Evidence

- The control is window class `TENClass` with procedure `TENProc` (`0x4F230D`). Its state block is a global handle in its window's first long. `0x470` is `0x4E59F0`; `0x471` is `0x4E61FA`, which writes the whole object at `0x4F05E5`; `0x472` is `0x4F1D4F`; `0x46A` is `0x4F125F`, which realigns the lines at `0x4F2CED` when *wparam* has bit 1; `0x478` is `0x4F2016`; `0x47A` is `0x4EE9A2`; `0x47B` is `0x4EF9F1`.
- The fonts are made at `0x4E794D` through `0x4DEB14`, which looks the face up in the document's face map and font list. The runs are merged at `0x4ED09F` (equal formats by `0x4ED01F`). The lines are laid out at `0x4E7BE0`, which writes each at `0x4E6FB1`. A word too long for a line is broken by `0x4E74BD`, a binary search over `GetTextExtentPointA` (`0x4F32A4`). The widest word is `0x4F03B0`; the extra 1 is the return value of `GetTextExtentPointA` added at the last word.
- At a negative width `0x4E74BD` finds no character fits, and `0x4E7BE0` steps back to the word's start: on `Generated/Layout/TitleWrappedInWords`, 58 wide between its margins, a title side width (`0x0020` offset 24) over 25 leaves the centre title a negative width, and the program calls `0x4E74BD` until the harness's budget stops it (`Harness/tests/test_findings.py`). `PagesTests` checks the reader lays that title out a character a line.
- A label's width is `0x44092D`.
- **The largest object**: `0x4F05E5` adds up the header (`0x50`), the lines (`0x30` each), the runs (`0x50` each) and the text padded to even, and returns 0 for no object when that is over `0x7FFF` (`0x4F0732`), or when it is over `0x7FFF` with a special text's padding and a picture's data added (`0x4F07ED`). On `Generated/Text/WrapTooLong`, 10,000 words wrapped at 53, `0x471` returns 0; with 900 words it returns an object (`test_a_wrapping_text_too_long_to_store_keeps_its_one_line_text`).
- Making the control: the sizing driver calls `CreateWindowExA` at `0x43F7AD` for class `TENClass`, 0x22B8 by 8, with a creation block of the document's font list (`+0x1C6`), face map (`+0xB6`), face, size and style (`+0x24A` to `+0x252`) as the run, shadow, colours and alignment (`+0x256`). `WM_CREATE` (`0x4E6261`) takes the width and limit from the client rectangle, the alignment and name format from the block's `[0x19]` and `[0x1A]`, and the run from `[0xE]` to `[0x18]`. The document's format is set when the program makes a document (`0x4B0E63`): face 0, 14 points when `[ebp+0x10]` is `0x60`, else settings at `0x52D064` to `0x52D06C` that are 0 in the image. `OpenedTests` compares the blank the driver read back, at the first box measure, for the 841 sample charts and 600 fuzzed ones.
- `Harness/orgharness/textcontrol.py` records every sequence of messages to the control as the program opens a chart, with the control's state before and the object it gives back. `TextControlTests` replays 11,985 of them on the C# control and compares the objects byte for byte (the font handles only as present or not): from `Samples/Lots.opx`, the 734 generated samples, charts from the corpus that take a branch none of those did, and the name formatter on 91 names in every format. `MeasureTests` measures the 5,792 recorded boxes with the C# control as well, labels included, and they match the program.
