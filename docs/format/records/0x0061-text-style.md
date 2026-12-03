# `0x0061` TextStyle

One formatting property of a piece of text. A `0x4010` text style section is a list of them.

| | |
|---|---|
| Length | 8 |
| Found in | `0x4010` |
| C# | `TextStyleRecord` |

## Layout

| Offset | Type | Field |
|---|---|---|
| 0 | u16 | property id |
| 2 | u32 | value |
| 6 | u16 | **character position**: for a run property, the zero-based character where the run starts; 0 for a paragraph property |

## Where style sections appear

| Section | Holds |
|---|---|
| in the canvas (`0x4003`) | the default for every property |
| after a box field's text, a title part's text or a text box's text | the paragraph properties that differ from the defaults, and each run's changes |

Text is rich: formatting can change part-way through. The text is a list of **runs**, and for each run the program writes only the run properties that changed from the run before. In `Samples/Plus/Level2.opx` one box's font changes to font 1 at character 8.

## Properties

"Run" properties can change within the text. "Paragraph" properties apply to the whole text.

| Id | Kind | Meaning | Value | Canvas default |
|---|---|---|---|---|
| `0x01` | run | font style | bit 0 bold, bit 1 italic, bit 2 underline | 0 |
| `0x02` | run | font | an index into the [font table](0x0025-0x009c-fonts.md) | 0 |
| `0x03` | run | text colour | RGB4 | black |
| `0x04` | – | date code | read only in practice; [below](#date-codes) | – |
| `0x05` | paragraph | **show the field's label** before the text | 0 or 1 | 0 |
| `0x06` | paragraph | **wrap the text** | 0 or 1 | 1 (0 on boxes and shapes) |
| `0x07` | paragraph | **alignment** | 0 left, 1 centre, 2 right | 6; [below](#the-alignment-default) |
| `0x08` | paragraph | **name format** | 1–28 ([name formats](../name-formats.md)) | 0 |
| `0x09` | run | font size | points | 14 |
| `0x0A` | run | text shadow colour | RGB4 | 0 |
| `0x0B` | run | text shadow second colour | RGB4 | white |
| `0x0C` | run | text shadow vertical offset | signed, view units | 0 |
| `0x0D` | run | text shadow horizontal offset | signed, view units | 0 |
| `0x0E` | run | text shadow type | 0, 1, 2, 7 or 8 ([line-shadow codes](0x0092-shadow.md#line-and-text-shadow-codes)) | 0 |
| `0x14`–`0x16` | – | special text, such as an inserted date | [below](#special-text) | – |

The canvas default section is written in the order `06 08 07 05 02 09 0E 0A 0B 0C 0D 01 03`.

### Notes on particular properties

**Font (`0x02`).** An index with no font is read as the first font that exists.

**Field labels (`0x05`).** When set, the box shows the field definition's label and ": " before the value ([field labels](../../rendering/text.md#field-labels)).

**Alignment (`0x07`).** The reader takes 1 as centre, 2 as right and every other value as left.

**Name format (`0x08`).** A field with a name format is a Name field: [FieldKind](0x0010-0x0012-field-definitions.md) is 1 when it is set and 2 when it isn't. A box's text takes its format from the field definition.

**Text shadow (`0x0A`–`0x0E`).** The five come from one structure, the same shape as a box's shadow, and are written together whenever it changes. The 3D Gold style has a shadow of type 7 or 8, offsets of 1 and the colour `40 40 40`. How text shadows are drawn, and how they change a box's size, is in [text shadows](../../rendering/text.md#text-shadows).

### The alignment default

The canvas default for property `0x07` is **6**, which isn't one of 0, 1 or 2. The canvas default stores raw Windows `SetTextAlign` flags, where 6 is centre and 2 right.

Because no real alignment ever equals 6, every box, title part and text box carries its own property `0x07`, and the default's value never takes effect.

### Date codes

Property `0x04` appends today's date to the text when the low byte of its value is `%`. The next byte picks the format, in C `strftime` terms:

| Byte | Format |
|---|---|
| `1` | `%B %d, %Y` |
| `2` | `%d %B %Y` |
| `4` | `%d/%m/%y` |
| `5` | `%m-%d-%y` |
| anything else | `%d-%m-%y` |

The writer emits this property only with the value `0x29`, which the reader ignores, for a hidden box in a group of file layout style 6.

### Special text

Ids from `0x14` mark special text. The id is the program's internal kind − 30000 + 20. The reader accepts ids `0x14`–`0x16` and stores the value with the kind. It ignores ids `0x0F`–`0x13` and anything above `0x16`.

## Reading runs

The reader keeps a current run, which starts at character 0 with the canvas defaults. For each run property:

- if its position equals the current run's start, it changes the current run;
- if its position is greater, the current run ends there and a new run starts with the old one's formatting and this property applied;
- if its position is less, or above 29 000, it is ignored.

So run properties must be in ascending order of position, as the writer produces them.

## Versions

Microsoft's edition has no command for several of these, but honours them when a file has them.

| Property | Microsoft's edition | When opening a chart from another edition |
|---|---|---|
| underline (`0x01` bit 2) | Drawn and saved, but the Font dialog doesn't offer it. | Cleared: "Change the style of some of your text". |
| field labels (`0x05`) | Shown when set. | Cleared: "Remove field labels". |
| wrapping (`0x06`) | Honoured. | Cleared: "Unwrap text in fields". |
| name format (`0x08`) | Chart-wide ([name formats](../name-formats.md#where-the-format-is-kept)). | "Exclude name-formatting of your fields". |

## Evidence

- The property table is the program's text-style writer.
- In memory: field labels are text flag `0x1000` (which also appears at [`0x0071`](0x0071-number-format.md) offset 2), wrapping is text flag `0x02`, and text flag `0x4000` means "a name format is set".
- Wrapping and name formats are set through the exported `_PGTextAtt`; wrapping when its request mask has bit `0x40`.
