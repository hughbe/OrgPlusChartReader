# The property stream

OrgPlus 5's own form of a chart: a tree of objects, each with an id and a set of properties. It is the body of the document that an OrgPlus 5 file holds in its [`0x4023`](records/0x4023-embedded-document.md) section, and of an `.ovx` file. `OrgPlus5Document.Project` reads it.

Nothing in it is like the records of the rest of the format. Values inside properties are little-endian; packed integers are big-endian.

## The encoding

**A packed integer** is one, two or four bytes, told apart by the first:

| First byte | Length | Value |
|---|---|---|
| `C0`–`FF` | 1 | −1 − (byte & `0x3F`): −1 to −64 |
| `80`–`BF` | 2 | (byte & `0x3F`) << 8, plus the next byte: 0 to `0x3FFF` |
| `00`–`7F` | 4 | the four bytes, most significant first, plus `0x4000` |

**An object** is:

1. its [class](#the-classes) and its id, two packed integers;
2. its properties, then the byte `FF`;
3. the objects inside it, each in this same form;
4. the end, two packed integers of −1: `C0 C0`.

**A property** is a packed integer that gives its tag less 63, then its value. The tag is the property's key << 4, plus its type. A tag of −1, which is the byte `FF`, ends the properties.

| Type | Value |
|---|---|
| 0 | 1 byte |
| 1 | bytes |
| 2 | 2 bytes |
| 3 | text, UTF-16 |
| 4 | 4 bytes |
| 5 | 4-byte numbers |
| 6 | 8 bytes: an amount of money, in ten-thousandths |
| 7 | 8-byte numbers |
| 8 | an `f64` |
| 9 | `f64`s |
| 10 | a packed integer, usually the id of another object; −1 for none |
| 11 | text, one byte to a character. The writer uses it when every character is below U+0100. |
| 12 and above | nothing |

Types 1, 3, 5, 7, 9 and 11 start with a packed integer that gives their length in bytes less 64.

The stream is one object, the project, so it ends when the project does. An `ov5` document can have bytes left over after that, which are never read.

**References.** A property that refers to another object holds its id. The class isn't stored: it follows from the property. Formatting is shared this way. The project holds each font, line, shadow and so on once, and boxes refer to it.

**Key 0** is the same in every class: a text value is the object's name, and a packed integer is a number that no other object of the project has. An object can have both.

## The classes

| Class | Name here | What it is |
|---|---|---|
| -8 | Person | A person, with a value for each field that belongs to a person |
| -9 | Office | The office a box stands for: who holds it |
| -10 | Index | A directory of the people in the chart |
| -11 | Report | A report |
| -12 | Profile | A profile page of one person |
| -13 | Conditions | The conditional formatting of a chart |
| -14 | BoxFilter | A named set of boxes, chosen by a condition |
| -15 | BoxDesign | The formatting a condition gives a box |
| -16 | Design | A named design of part of a chart |
| -17 | Scenario | A version of the chart, with its own people and offices |
| -18 | FieldDefinition | A field |
| -19 | BoxLayout | Where the fields go inside a box |
| -20 | Spacing | The spacing round boxes, in inches |
| -21 | PageSetup | How a sub-chart is printed |
| -22 | Shadow | A shadow |
| -23 | BoxFormat | The shape and border of a box |
| -24 | Background | A background |
| -25 | Line | A line |
| -26 | Arrow | The end of a line |
| -27 | TextFormat | The size, weight and colour of text |
| -28 | Font | A typeface |
| -29 | MoneyFormat | How money is written |
| -30 | NumberFormat | How a number is written |
| -31 | PictureFormat | The size and alignment of a picture |
| -32 | PictureFile | A picture: its bytes, or where to find them |
| -34 | ChartCache | A list of charts |
| -35 | Author | Who made the document |
| -36 | Drawing | A shape drawn on the chart |
| -37 | FieldFormat | How a box shows one field |
| -38 | Connector | A line between boxes |
| -39 | Position | A box or a group on a sub-chart, with the ones below it inside it |
| -40 | Title | A title, header or footer of a sub-chart |
| -41 | SubChart | A page of a chart |
| -42 | Chart | A chart |
| -43 | AuxiliaryLine | A line of its own kind between boxes; no sample has one |
| -44 | AuxiliaryFormat | How an auxiliary line is drawn; no sample has one |
| -45 | Record | An office's place in a hierarchy |
| -46 | FieldValue | What a person or a box has in a field; its id is the field's |
| -47 | Hierarchy | The tree of offices, and the charts that show it |
| -48 | Project | The document |
| -49 | DesignMap | The designs for the boxes of a chart, a hierarchy or the project |
| -50 | DesignList | The designs for boxes at one level |
| -51 | DesignItem | One thing a design sets |
| -52 | ConditionItem | A condition and the formatting it gives |
| -53 | ProfileItem | A field on a profile page |
| -54 | IndexItem | A column of a directory |
| -55 | ReportSummary | A summary line of a report |
| -56 | ReportColumn | A field shown in a report |
| -57 | ReportSort | A field a report is sorted by |
| -58 | ReportGroup | A field a report is grouped by |
| -59 | BoxField | A field in a box |
| -60 | BoxLabel | A label in a box |
| -61 | Separator | A separator in a box |
| -62 | BoxRow | The fields and labels of one cell of a box |
| -63 | BoxCell | A cell of a box: its id is the column in the high word and the row in the low one |
| -64 | GridLine | A line between two cells of a box |

−33 isn't in any sample. The names are this library's (`OrgPlus5Class`); [Evidence](#evidence) gives the program's.

A class above 0, directly inside the project, is one of the program's own settings: the place of a window or the last choice in a dialog. Property 1 repeats the class, and property 2, 3 or 4 is the value.

## The chart

```
Project
    Author, and the shared formatting: Font, TextFormat, Line, Shadow, Background, BoxFormat, ...
    FieldDefinition ...
    DesignMap, BoxFilter, Profile, Report, Index
    Scenario
        Hierarchy
            Record ...
            Chart
                SubChart
                    Title ...
                    Position (id -1)
                        Position            the top box
                            FieldFormat ...
                            Connector ...
                            Position ...    the boxes below it
                Drawing ...
        ChartCache
        Office ...
        Person
            FieldValue ...
```

A **position** is a box on a chart, and the positions inside it are the boxes below. Its **office** has the same id, and property 1 of the office is the **person** who holds it. The person's **field values** are the text of the box: a field value has the id of its field. So to get the name in a box, take the position's id, the office with that id, the person in its property 1, and that person's field value for the Name field.

**Groups.** A position without an office is a group, which draws no box. Nearly all of them hold a box's assistants. A group has no property 5.

**Sub-charts.** Each sub-chart is a page. A box whose staff are on another page is there twice, with the same id: once as a box of its manager's page and once at the top of its own.

## Properties

Properties not listed here are ❓: their meaning isn't known, and `OrgPlus5Property.Name` is null for them. Colours are `0x00BBGGRR`. Lengths are in inches, as `f64`s.

### The document and its contents

| Class | Properties |
|---|---|
| Project | 1 the last unique number given out; 2 the kind and, in the high word, the template type, as in [`0x0004`](records/0x0004-document-header.md); 3 🟡 the date it was created; 5 the date it was saved |
| Author | 1 name; 4 date |
| Office | 1 the person, or none for a vacant office |
| FieldValue | 1 a picture file; 2 text; 3 money; 4 a number or a date; 6 the target of a link |
| PictureFile | a stored picture: 1 the format (2 GIF, 4 JPEG), 2 its bytes, 3 the file it came from. A linked one: 4 the kind of link, 5 its address |
| ChartCache | 1 the unique number of each chart, repeated |

**FieldDefinition**, a field:

| Key | |
|---|---|
| 0 | name |
| 1 | what it holds: `0x101` text, `0x201` a postal code, `0x401` a telephone number, `0x501` a social security number, `0x601` a title, `0x702` a name, `0x806` a date, `0x904` a number, `0xA03` money, `0xC05` a photograph. `0x10000` is added for a formula. |
| 2 | 1 typed in, 3 worked out by a formula |
| 3 | options; 8 is a link |
| 6 | how its value is written: a NumberFormat, a MoneyFormat or a PictureFormat, or for a date the format as text, such as `%d-%b-%y` |
| 7, 8, 9 | its Font, TextFormat and Shadow |

A formula's property 4 is 16 bytes that look like memory the program never set. The formula itself isn't in the samples' field definitions.

### Boxes

**Position**:

| Key | |
|---|---|
| 1 | options: 1 it heads its own sub-chart, 2 it has boxes below it, 4 they are on another sub-chart, `0x100` its branch is collapsed, `0x200` it is hidden, `0x400` its picture is hidden, `0x800` its width follows its text, `0x1000` its height does |
| 2 | width and height |
| 3 | 🟡 an offset; 0, 0 in every sample |
| 4 | 🟡 how far its branch has been moved |
| 5 | the [style](#branch-styles) of its assistants |
| 6 | the style of the boxes below it |
| 7, 8, 9 | the box's Shadow, Background and BoxFormat |
| 10 | BoxLayout |
| 11 | Spacing |
| 12, 13 | the Shadow and Line of the lines below it |
| 14, 15 | the Arrow at their start and end |

#### Branch styles

| Value | Style |
|---|---|
| 0–2 | tree |
| 3–5 | staggered tree |
| 6, 7 | two columns; as a tree |
| 8, 9 | four columns; as a tree |
| 10, 11 | one column; on the left |
| 12, 13 | one column, centred; on the left |
| 14, 15 | list; on the left |
| 16, 17, 18 | box: centred, right, left |
| 19 | superior box |
| 20 | co-managers |
| 21 | assistants. The bits above the low five say how: `0x15` and `0x35` one column, and one column on the left; `0x55` two columns; `0x75` superior box; `0x95`, `0xB5` and `0xD5` a row to the right, to the left and centred; `0xF5` box |

| Class | Properties |
|---|---|
| FieldFormat | how a box shows one field, whose id it has: 1 Font, 2 TextFormat, 3 Shadow, 4 PictureFormat |
| Connector | 1 Shadow, 2 Line, 3 and 4 the Arrow at its start and end |
| BoxLayout | 1–4 the top, left, right and bottom margins; 5 rows; 6 columns |
| BoxCell | its id is the column << 16 plus the row. Row `0xFFFE` is the header and `0xFFFF` the footer. |
| GridLine | its id is the row or column it is before; 1 Line |
| BoxField | 2, 3 the Line above and below; 4 the FieldDefinition |
| BoxLabel | 2, 3 as a field; 4 Shadow; 5 Font; 6 TextFormat; 7 the text |
| Spacing | the space round a box: 1 top, 2 bottom, 3 horizontal, 4 vertical |

### Pages

| Class | Properties |
|---|---|
| SubChart | 1 Shadow, 2 Background, 3 BoxFormat, 5 position |
| Title | its id says which: 0 the title; 1, 2, 3 the header's left, centre and right; 4, 5, 6 the footer's. 1 width, 2 Shadow, 3 Font, 4 TextFormat, 5 the text, as RTF |
| Drawing | 1 the kind (1 a line, 4 text, 6 a photograph); 2 options; 3 its rectangle; 4 the text, as RTF; 6 PictureFile; 10 Shadow; 11 Background; 12 BoxFormat; 13 the text's Shadow; 14 Font; 15 TextFormat, or PictureFormat for a photograph |
| PageSetup | 1 options (1 centre across the page, 2 centre down it); 2 the four margins; 3 paper size; 5 orientation (2 landscape); 6 the paper's kind (1 letter, 9 A4, 0 for the size in 7); 8 🟡 the printer's own margins; 9 how far pages overlap; 10, 11 pages across and down; 12 scale, as a percentage |

### Formatting

| Class | Properties |
|---|---|
| Font | 1 the typeface; 2 the character set |
| TextFormat | 1 size, as minus the points; 2 weight; 3 colour; 4 options: `& 6` is the alignment (0 left, 2 right, 6 centred), `0x100` italic, `0x200` underlined, `0x400` struck out, `0x800` show the field's name before it |
| Line | 1 style (5 none, `0x12000` solid, `0x12001` dashed, `0x12002` dotted); 2 colour; 3 width; 4 direction |
| Arrow | 1 height, length and offset; 2 style |
| BoxFormat | 1 the border (0 none, 1 hairline, 2 single, 3 double, 4 triple, 5 quadruple, then pairs such as 7 double and single); 2 its colour; 3 its line, as a Line's style; 4 the shape (1 rectangle, 2 rounded, 3 octagon) |
| Shadow | 1 style (0 none, 1 drop, 7 raised, 8 sunken); 2 direction; 3, 4 the shadow's and the highlight's colour; 5, 6 how far it is moved across and down |
| Background | 1 `& 0x7F` is the style (0 transparent, 1 a colour, 2 a gradient, 3 a texture, 4 a picture), and `0x80` aligns it to the box; 2 colour. For a gradient 3 is its type, style and variant and 4 the second colour. For a texture or a picture 3 is the PictureFile and 4 the PictureFormat. |
| PictureFormat | 1 options: the alignment, `0x100` keep its proportions, `0x200` stretch it; 2 size |
| NumberFormat | 1 digits in a group; 2 the thousands separator; 3 decimal places; 4 the decimal point; 5 how a negative is written; 6 a zero before the point |
| MoneyFormat | 1–5 as a number; 6 how a positive is written; 7 the currency's symbol; 8 a zero before the point |

### Lists, profiles and reports

The classes Index, IndexItem, Profile, ProfileItem, Report and those that start with Report hold the fonts, text formats and backgrounds of the parts of each page. ❓ Which part each belongs to isn't known, so `OrgPlus5Property.Name` numbers them: `Font1`, `Font2`. BoxFilter's property 1 and Report's property 1 are conditions as bytes, ❓ which aren't decoded.

## Reading

- Check each length against what is left of the stream before using it.
- An id is only unique within its class. The same id can occur again: a box is repeated at the top of its own sub-chart.
- Take a class or a key you don't know as data to skip: the type gives its length.

## Versions

Only OrgPlus 5 has this stream. The samples come from several of its builds, and their streams have the same form. The document's header gives the [version of the format](records/0x0004-document-header.md#what-the-values-mean), 1.1 in every file.

## Evidence

- `HCOpx5.dll` 5.0.137. A packed integer is written at `0x1010BB10` and read at `0x1010C8C0`. A property is read at `0x1010CF60`, with a switch on its type at `0x1010D57C`, and written at `0x1010D5E0`. `0x10054450` writes key 0.
- The program's own names are in its run-time type information: `CPerson`, `COffice`, `CPosition`, `CFieldVal` and so on. Each class has a routine that writes its properties: `CProject` `0x100DBBB0`, `CAuthor` `0x100E5990`, `CPosition` `0x1009A720`, `CFieldDef` `0x10050760`, `CTextFmt` `0x100DB6B0`, `CLine` `0x100D5030`, `CShadow` `0x100D9E30`, `CBackground` `0x100C41C0`, `CSubChartFmt` `0x100DA970`, `CPictureUrl` `0x100D7B60`, `CBoxLayout` `0x100C5660`, `CItemField` `0x100CD580`, `CItemLabel` `0x100CCA50`, `CSubChart` `0x100BD110`, `CSubTitle` `0x100C1A20`, `CChart` `0x10069410`, `CDrawing` `0x1007C2E0`.
- The properties' meanings come from `HCOpml.dll`, which loads the same classes from OrgPlus's XML format, where every value is named. `0x10013B10` there has the branch styles.
- All 68 of OrgPlus 5's sample charts and templates are read to the end of the project, and all but eight `ov5` documents to the end of the stream: `test_orgplus5_property_stream`, `OrgPlus5_Charts_HoldTheirDocument`.
- In all 68, every property named above as a reference to one class holds the id of an object of that class.
- The office count in the document's header equals the number of offices in the stream. The 43 positions with no office are the 43 with no property 5: 41 have an assistants' style and two, in `Acme_Computers.opx`, another.
- C#: `PropertyStream_EveryType`, `OrgPlus5_Project_GivesTheChart`.
