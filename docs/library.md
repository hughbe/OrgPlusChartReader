# The C# library

`OrgPlusChartReader` (.NET 10, in [`Explorer/OrgPlusChartReader`](../Explorer/OrgPlusChartReader)) reads a chart file, writes it back and renders it.

It is packed as the NuGet package `OrgPlusChartReader`, with [its own README](../Explorer/OrgPlusChartReader/README.md) and its version in the project file:

```bash
dotnet pack Explorer/OrgPlusChartReader -c Release -o out
```

The API is pre-release: names change as findings name fields.

## Reading a file

```csharp
using OrgPlusChartReader;

var chart = OrganizationChart.Open("chart.opx");

foreach (var record in chart.Records)
{
    Console.WriteLine(record.Id);
}
```

| Member | |
|---|---|
| `OrganizationChart.Open(path)`, `OrganizationChart.Open(byte[])` | Opens a chart from any file the library reads: an `.opx` or `.ops` chart; an Org Plus `.ORG` chart, imported as the program imports it ([`.ORG` files](#org-files)); or a Word, Excel or PowerPoint document or OLE storage, whose first chart it opens ([charts embedded in documents](#charts-embedded-in-documents)). Throws `InvalidDataException` when there's no chart, or a malformed one. |
| `OrganizationChart(Stream)`, `OrganizationChart(byte[])` | Parses an `.opx` or `.ops` file and nothing else. The stream is left open. Throws `InvalidDataException` for a malformed file, a truncated one included. |
| `Records` | The top-level records and sections, in order. The last is the footer. The list can be changed: see [writing a file](#writing-a-file). |
| `Footer` | The [footer record](format/records/0x0fff-footer.md). |
| `SlackBytes` | Any bytes between the root section and the footer ([slack bytes](format/container.md#slack-bytes)). Settable. |
| `IsChecksumValid` | Whether both checksums match. A mismatch doesn't stop the file being read. |

### Records

Every item is an `OrganizationChartRecord` with an `Id`, its payload `Payload` (a `Memory<byte>`) and the payload's length `RecordSize`.

- A record whose format is understood comes back as its own class, such as `BorderRecord`, with a property for each field. `OrganizationChartRecord.Create` maps each id to a class in `Records/`.
- A **section** is an `OrganizationChartSubstream`, whose `Records` are its children.
- Anything else is a plain `OrganizationChartRecord`.

A record's properties read its payload each time they are read, and setting one writes the payload. Nothing is decoded when the file is read: the chart keeps one copy of the file, and each record's payload is a slice of it. A record is refused as the file is read only when its payload is too short for its fields.

`Properties` lists a record's public properties with their values, in the order they are declared, and can set them. The dumper prints records with it, and tools can use it to show or change a record's fields without knowing its class.

#### How a record class declares its fields

A field at a fixed offset is a partial property with an attribute that says where it is and how it is stored:

```csharp
public partial class ShapeColorRecord : OrganizationChartRecord
{
    [U16(0)]
    public partial ushort Size { get; set; }

    [Rbg(4)]
    public partial Color Color { get; set; }

    /// <summary>Whether the shape has the default fill (the colour's flag byte is 1).</summary>
    [U8(7, TrueWhen = 1)]
    public partial bool IsDefault { get; set; }
}
```

A source generator (`Explorer/OrgPlusChartReader.Generators`) writes each property's accessors, the record's shortest allowed payload (`FieldsEnd`), which the base class checks as the file is read, and `Properties`. The attributes are in `RecordFields.cs`:

| Attribute | Stored as |
|---|---|
| `U8`, `U16`, `I16`, `U32`, `I32`, `I64`, `F64` | a little-endian number. A property of an enum type, or of a different integer type, is cast. A `bool` is true when the value isn't 0, or with `TrueWhen`, when it is that value |
| `Rbg` | a colour as red, blue, green and a flag byte, which setting the colour leaves as it was |
| `Rgb` | a colour as red, green, blue |
| `Text(offset, length)` | text in code page 1252 in a field of that length, padded with NULs |
| `CText` | NUL-terminated text. Setting it resizes the record |
| `TextToEnd` | text to the end of the record, written with a NUL after it |

A setter for a `bool` writes only when the value changes, so a flag the program stored as 2 stays 2 when it is set to true. Fields whose place depends on other fields, such as a list after its count, are written by hand with the base class's `Read*` and `Write*` methods.

The classes mostly share the names these pages use; [the exceptions](format/records/README.md#names-in-the-c-reader) are listed with the record index.

### `.ORG` files

`OrgPlusChart` reads Org Plus's older [`.ORG` format](format/org.md). It keeps the file's bytes and decodes a string (code page 437) only when asked for it, so reading allocates little beyond the file.

```csharp
var org = new OrgPlusChart(File.ReadAllBytes("chart.org"));
foreach (var record in org.Records)
{
    Console.WriteLine($"{record.Id} under {record.ManagerId}: {record.GetLine(0)}");
}
```

| Member | |
|---|---|
| `OrgPlusChart.IsOrgPlusChart(byte[])` | Whether the data starts as a `.ORG` file does. |
| `Version`, `GetItem(n)`, `GetItemNumber(n)`, `HasItem(n)` | The version and the header items by number, as text or read as `atoi` reads them. |
| `ShowsField(set, field)`, `ShowsNameLast`, `GetAmountHiddenAt(i)`, `LowestLevelStyles`, `NameFormat`, `GetFieldName`, `GetTitleLine`, `DefaultBoxStyle`, … | The items whose meaning is known, by name: which fields each of the three [template sets](format/org.md#templates) shows, and so on. |
| `Records` | `OrgPlusRecord`s: `Id`, `ManagerId`, `Kind`, `LineStyle`, `BoxStyle`, `ShowsOnlyAmounts`, `HidesAmounts`, `SubordinateStyle`, `GetLine(i)`, `GetAmount(i)`, and every field by number with `GetField(n)`. |

The reader gives the lines as stored; it doesn't apply the changes the program makes on import ([text lines](format/org.md#text-lines)).

`OrgPlusImport` does what the program does on import: it builds the chart the program saves after reading a `.ORG` file and converting it ([importing](format/org.md#importing), [the four fields kept](format/versions.md#the-four-fields-kept)), so the usual reader, layout and renderer can draw it.

```csharp
var chart = new OrganizationChart(OrgPlusImport.ToOpx(org));
foreach (var field in OrgPlusImport.GetKeptFields(org))
{
    Console.WriteLine($"{field.Name}: .ORG field {field.Field}{(field.IsNew ? " (new)" : "")}");
}
```

The bytes match what the program saves, but for the values it works out when it lays the chart out, marker lines (`@ ^ ] > )` at the start of a line, [marker lines](format/org.md#marker-lines)) included. Where the program refuses a chart because an orphan has subordinates ([the tree](format/org.md#the-tree)), `ToOpx`, `ToChart` and `GetKeptFields` throw `InvalidDataException`; ❓ the charts it refuses as too large are still imported ([open questions](reverse-engineering/open-questions.md#importing-org)). An import takes about 15 µs and 20 KiB for a chart of a dozen boxes, and grows in step with the boxes.

### Text files

`OrgPlusText` reads a `.TXT` or `.TAB` file as the program's text importer does ([text files](format/text.md)): records up to each carriage return, fields split at commas outside quotes or at tabs, at most 30 fields and 3000 bytes a record, and only the records before the first with another number of fields. `OrgPlusTextImport` builds the chart the program saves, given the columns dragged up to make the employee's name and the manager's name.

```csharp
var text = OrgPlusText.Load("staff.txt");   // the extension picks the separator
var chart = OrgPlusTextImport.ToChart(text, employee: [1, 0], manager: [2]);
foreach (var field in OrgPlusTextImport.GetKeptFields(text, [1, 0], [2]))
{
    Console.WriteLine($"{field.Name}: column {field.Field}{(field.IsNew ? " (new)" : "")}");
}
```

| Member | |
|---|---|
| `OrgPlusText(byte[], OrgPlusTextSeparator)`, `Load(path)`, `SeparatorOf(path)` | Reads a file. With no carriage return it throws `InvalidDataException`, as the program refuses it. |
| `RecordCount`, `FieldCount`, `ColumnCount` | The records read, the first record's number of fields, and the columns read (at most 30). |
| `DifferentRecord`, `AsksBeforeImporting` | The first record with another number of fields (−1 for none), and whether the program asks before importing the records before it. |
| `HasField`, `GetField`, `GetFieldBytes` | A field's text, as a string or as bytes in code page 1252; `HasField` is false for one the 3000 bytes lost. |
| `OrgPlusTextImport.ToOpx`, `ToChart`, `GetKeptFields` | The chart, as the program saves it, and the four fields the conversion keeps. With no employee's or no manager's columns the boxes fill the chart a level at a time. They throw `InvalidDataException` when the managers make a loop, and `ArgumentException` for a column out of range or given twice. |
| `WindowsCollation.Compare`, `SortKey`, `MaxKeyLength` | Compares code page 1252 strings as Windows NT's `lstrcmpA` and, ignoring case, `lstrcmpiA` do, which is how the importer matches names ([names](format/text.md#with-names)). |

The bytes match what the program saves. Unlike the program, the importer takes more than 2000 records, more than 146 groups and charts past the size limit ([the program's limits](format/text.md#the-programs-limits)). On 2,000 records (`TextImportBenchmarks`), reading takes 0.17 to 0.25 ms and 140 KB, about twice the file's size. Importing takes 1.1 to 1.6 ms, and allocates 25 KB beyond the 670 KB file it returns.

### Charts from another edition

A chart another Org Plus edition wrote (its [writer id](format/records/0x0002-0x0003-version.md) isn't 4) is converted by the program when it opens it ([opening a chart from another edition](format/versions.md#opening-a-chart-from-another-edition)). `OtherEditionConversion` makes the chart it then holds, as the file it would save, and the changes its message lists:

```csharp
var original = OrganizationChart.Open("SAMPLE2.OPX");
if (OtherEditionConversion.Applies(original))
{
    byte[] opx = OtherEditionConversion.ToOpx(original, out var changes);
    foreach (var line in OtherEditionConversion.Messages(changes))
    {
        Console.WriteLine(line);
    }
}
```

| Member | |
|---|---|
| `Applies(chart)` | Whether the program converts the chart: its writer id isn't 4. |
| `ToOpx(chart)`, `ToOpx(chart, out changes)` | The converted chart as an OPX file with writer id 4, and the `OtherEditionChanges` flags, one for each line of the program's message. |
| `Convert(chart)` | The chart as the program holds it once open: converted when `Applies`, else the chart itself. |
| `Messages(changes)` | The message's lines, in the program's order. |

`Chart.From` applies the conversion itself, so a chart from another edition is laid out and drawn as the program shows it, including where it was centred down the page before the conversion cleared that ([the saved anchor y](rendering/page.md#the-saved-anchor-y)). The bytes match what the program saves, but for field 0's kind, which the program sets to 1 when it reopens the file.

### Charts embedded in documents

Most charts were made inside Word, Excel or PowerPoint, which keep them as embedded objects. `EmbeddedChart.Find` finds them ([embedded charts](format/embedding.md)):

```csharp
using OrgPlusChartReader.Embedding;

foreach (var embedded in EmbeddedChart.Find(File.ReadAllBytes("report.doc")))
{
    Console.WriteLine($"{embedded.Path}: {embedded.Data.Length} bytes");
    if (embedded.IsOpx)
    {
        var chart = embedded.Open();
    }
}
```

| Member | |
|---|---|
| `EmbeddedChart.Find(byte[])` | Every chart in a compound file (`.doc`, `.xls`, `.ppt`, an object's own storage), an Office Open XML package (`.docx`, `.xlsx`, `.pptx`), the `ORGPLUS.4` clipboard block or a chart file. Throws `InvalidDataException` for a malformed compound file or package. |
| `Path` | Where the chart was: storages and streams separated by `/`, a package part or PowerPoint record holding a storage before a `!`, such as `ObjectPool/_1001/CONTENTS` or `ppt/embeddings/oleObject1.bin!CONTENTS`. |
| `Stream`, `StorageClass` | Which stream held it (`CONTENTS`, `\x01Ole10Native`, the clipboard block or a file), and its storage's class id. |
| `Data`, `IsOpx`, `Open()` | The chart's bytes, whether they are a chart of this format, and the chart read from them. Version 1.0's data is given whole, with `IsOpx` false. |
| `ClassId`, `Version1ClassId`, `OrgPlus5ClassId` | The class ids of Microsoft Organization Chart 2.0 and 1.0, and of OrgPlus 5. |

### OrgPlus 4 and OrgPlus 5

OrgPlus 4's charts are this format with some records of its own, which the reader names ([versions](format/versions.md#orgplus-4-and-orgplus-5)). Two need decoding across several records:

| Member | |
|---|---|
| `Background.Read(IEnumerable<BackgroundDataRecord>)` | A background from the `0x00A3` chunks of a `0x4020` section: its key, style, colours, gradient, file names and JPEG images ([backgrounds](format/records/0x4016-backgrounds.md)). `BackgroundKeyRecord`s refer to it by `Key`. |
| `OrgPlus5Document.Read(OrganizationChart)` | OrgPlus 5's own document, joined and decompressed from the file's `0x4023` section, or null for a chart without one. `new OrgPlus5Document(byte[])` reads a `.ovx` file. It gives the signature, the header, the property stream's bytes and `Project` ([embedded document](format/records/0x4023-embedded-document.md)). Throws `InvalidDataException` for an encrypted document. |
| `OrgPlus5Document.Project` | The chart in the property stream ([the property stream](format/property-stream.md)): `Root`, `Objects`, `Find(class, id)` and `PersonOf(position)`. Each `OrgPlus5Object` has a `Class`, an `Id`, `Properties` and `Children`; each `OrgPlus5Property` has a `Key`, a `Name` and a value. Objects and properties are structs over two arrays, so walking them allocates nothing. |
| `OrgPlus5Report.Read(OrganizationChart)` | The reports OrgPlus 5 keeps in a chart saved in OrgPlus 4's format ([reports](format/records/0x4022-reports.md)). |

An OrgPlus 5 file read as a chart is only its preview: one box and a picture.

The compound-file reader behind it is internal, and reads only what it is asked for: a stream's bytes are copied once.

The reader is more forgiving than the original program. It reads a file with bad checksums, and doesn't apply the program's [refusals](format/reading.md#what-the-original-program-refuses).

## Writing a file

```csharp
var chart = OrganizationChart.Open("chart.opx");
foreach (var name in chart.EnumerateRecords().OfType<FontNameRecord>())
{
    name.Value = "Arial";
}

chart.Save("arial.opx");
```

| Member | |
|---|---|
| `EnumerateRecords()` | Every record and section, depth first. |
| `ToBytes()` | The file as it is now: the signature, the records and sections in `Records`, `SlackBytes`, and a new footer with both checksums. |
| `Save(Stream)`, `Save(path)` | Writes `ToBytes()` to a stream or a file. |

A chart read and written without changes comes back byte for byte: every sample and every chart in the corpus does. Records and sections can be added to, removed from or moved between the `Records` lists; `OrganizationChartRecord.Create` makes a record from an id and a payload, and `new OrganizationChartSubstream(id)` an empty section.

The writer writes what the records hold. `ProgramSave.Apply(chart, fonts)` first makes the changes the 1995 build makes when it opens a chart and saves it ([what the program changes](writing.md#what-the-program-changes)), so that `ToBytes()` then gives the file the program would save:

```csharp
var chart = OrganizationChart.Open("chart.opx");
ProgramSave.Apply(chart, FontCatalog.Installed);
chart.Save("saved.opx");
```

It lays the chart out with the fonts given, because the save writes where the open's layout and pagination put things. Two optional arguments give the size of the program's chart window in view units at Actual Size (800 by 600, the harness's), which a chart at Size to Window is saved fitted to. It throws `InvalidDataException` for a chart the program refuses. Every sample the program opens comes out as the program saves it, byte for byte (`ProgramSaveTests`). [Writing](writing.md) has the rules a file must follow for the program to open it.

## Editing a chart

A chart's boxes can be added, removed, moved, typed into and styled, and lines, shapes, text boxes and connectors drawn, as the 1995 build's tools, menus and mouse do ([editing](editing.md)). `ProgramSave.Apply` then gives the file the program would save after the same edits:

```csharp
var chart = OrganizationChart.New();               // or OrganizationChart.Open("chart.opx")
var top = chart.TopBox!;
top.Name = "Ann Lee";
var bob = top.AddSubordinate();
bob.Name = "Bob";
bob.Title = "Sales";
var sue = bob.AddCoWorker(Side.Right);
var amy = top.AddAssistant();
sue.MoveTo(amy, Placement.Subordinate);
bob.Border = BorderRecord.BorderStyle.Double1;
bob.SetGroupStyle(GroupStyle.Column);
ProgramSave.Apply(chart, FontCatalog.Installed);
chart.Save("edited.opx");
```

| Member of `Box` | What the program does |
|---|---|
| `Name`, `Title`, `Comment1`, `Comment2`, `SetText(field, text)` | Types the field. A text that would make the chart larger than 22 by 17 inches is put back when the chart is saved. |
| `AddSubordinate()`, `AddCoWorker(side)`, `AddAssistant()`, `AddManager()` | Uses the box tool on the box, and returns the new box. |
| `Delete()` | Edit > Clear with the box selected. The last box of a chart stays, with its text emptied. |
| `MoveTo(target, placement)` | Drags the box onto `target` and drops it before or after it, or below it as a subordinate. Throws `InvalidOperationException` for a target that is the box or below it. |
| `Border`, `Shadow`, `BorderLine`, `Fill`, `BorderColor` | The Boxes menu's commands. |
| `SetGroupStyle(style)` | Select > Group, then a Styles menu command. Throws `InvalidOperationException` for the program's refusals, such as a row style on an assistant, after making the change the program makes instead. |
| `TextAlignment`, `TextColor`, `SetFont(face, points, style)` | The Text menu's commands on the box. `SetFont` changes only the parts given, as the Font dialog does with a part left blank. |
| `SetGroupLineThickness`, `SetGroupLinePattern`, `SetGroupLineColor` | Select > Group, then a Lines menu command. |
| `SetGroupBorder`, `SetGroupShadow`, `SetGroupBorderLine`, `SetGroupFill`, `SetGroupBorderColor` | Select > Group, then a Boxes menu command. A stack's boxes share one frame, which takes the command; a text list's boxes take no border or shadow. |
| `Copy(scope)`, `Cut()` | Edit > Copy with the box selected alone, with its branch (Select > Branch) or with its group (Select > Group), or Edit > Cut with the box selected. Returns the `CopiedBoxes`. |
| `Paste(copied, fonts)` | Edit > Paste with the box selected, and returns the boxes it made. The chart is laid out with `fonts`, which should be the ones it is saved with: a paste that would make it larger than 22 by 17 inches throws `InvalidOperationException` and leaves the chart as it was. |
| `Select()` | A click on the box: it is selected alone and becomes the current box. |
| `SetStyle(style)` | A Styles menu command with only this box selected: its group is split round it and the box's new group takes the style, or for `GroupStyle.Assistants` the box stays and the others go below it. |

| Member of `OrganizationChart` | What the program does |
|---|---|
| `SetLineThickness`, `SetLinePattern`, `SetLineColor` | Select > Connecting Lines, then a Lines menu command. |
| `BackgroundColor` | Chart > Background Color. `null` is the dialog's default swatch. |
| `DrawLine`, `DrawDiagonalLine`, `DrawRectangle` | Drags the drawing tool from one point to the other. Returns `false` when the program makes no shape, for a drag too short. |
| `DrawText(at, text)` | Clicks the text tool at the point and types the text. Returns `false` where the program makes no text box. |
| `Deselect()` | Clicks the selection tool on an empty part of the page: deselects every box and drawing object. |
| `CopyAll()` | Select > All, then Edit > Copy: copies the whole chart and leaves every box and line selected. |
| `DrawConnector(from, side, to, side)` | Drags the connector tool from a side of one box to a side of another. Returns `false` for a connector the program refuses: to the box itself, or a fifth on a box. |

`OrganizationChart.New()` is the chart File > New makes when it finds no template. Each edit is logged on the chart, and `ProgramSave.Apply` plays the log again on the chart as the program laid it out, because the save depends on the sizes the program kept between edits.

Every edit the harness makes in the program comes out byte for byte (`EditingTests`). A Copy or Cut the program refuses throws `InvalidOperationException`, as the box tools' refusals do.

## Rendering

The namespace `OrgPlusChartReader.Rendering` lays a chart out and draws it:

```csharp
using OrgPlusChartReader.Rendering;

var fonts   = FontCatalog.Installed;                // the TrueType fonts on this computer
var layout  = ChartLayout.Compute(chart, fonts);    // where everything goes
var drawing = layout.Draw();                        // what to draw, in order

File.WriteAllBytes("chart.png", drawing.ToPng(dpi: 96));
File.WriteAllText("chart.svg", drawing.ToSvg());
```

A drawing keeps its layout, and a layout the fonts it measured text with, so the picture's text is drawn with the fonts it was laid out with.

| Type | What it does | Documented in |
|---|---|---|
| `Chart` | The chart as the program holds it, built from the records in one pass. Groups and boxes are kept in flat arrays that refer to each other by index. Each box has its record, layout, border, shadow, and fields with their resolved text styles (`TextStyle`, which includes the name format and whether the label is shown). It also holds the canvas defaults, fonts, templates, page setup, title parts, the document's fields (`FieldDefinitions`: each field's index, kind and label, as the program reads them) and `File`, the file it was read from (for a chart from another edition, as the program converts it). | [the structure](format/structure.md) |
| `FontCatalog`, `FontFace`, `FontSize` | Text measurement that matches GDI's, from TrueType files. | [text](rendering/text.md#fonts) |
| `TrueType` | Reads the `head`, `hhea`, `hmtx`, `OS/2` and `cmap` tables. It chooses the character map in the order fontTools' `getBestCmap` does, as the harness does. | |
| `ChartLayout` | `ChartLayout.Compute(chart, fonts, pageWidth, pageHeight, today)` lays the chart out as the program's open does, from an `OrganizationChart` or a `Chart` built from one: it reads the groups, sizes the boxes, lays the groups out and settles the pages, then places the boxes, drawing shapes and connectors. | [rendering](rendering/README.md), [groups](rendering/groups.md) |
| `ChartDrawing` | `layout.Draw()` lists the primitives the program prints, in its order, and the metafile pictures it shows only on screen: the title, the shadows of the shapes and connectors, the walk of the groups' shadows, the shapes and connectors, and the walk of the groups' lines and boxes, each box's fields' text, labels and pictures included. `layout.Draw(area)` draws only what the program draws into that area, as it does for each printed page. `Texts` holds the strings its text primitives draw, `Images` the bitmaps its image primitives draw and `Metafiles` the metafiles its metafile primitives play, each by the primitive's `Item`. Bitmaps are drawn by `StretchDIBits`' rules, with frames round pictures in boxes. `layout.Draw(printed: true)` leaves the metafiles out, as the program's print does. | [drawing](rendering/drawing.md), [the walk](rendering/groups.md#drawing-the-groups) |
| `ChartRaster` | `drawing.Rasterize(dpi)` paints the primitives by GDI's rules and gives the pixels; `ToPng()` encodes them. `drawing.ToPng(dpi)` does both. | [rasterising](rendering/rasterising.md) |
| SVG | `drawing.WriteSvg(stream)` writes the primitives as an SVG document; `drawing.ToSvg()` returns it as a string. | [SVG](#svg) |
| `ChartPicture`, `DrawnImage` | A picture as its records hold it: a packed bitmap, a bitmap with a palette in bands, or a metafile (`ChartShape.Picture` for a picture shape, `ChartGroups.Pictures` for pictures in boxes). A `DrawnImage` is one `StretchDIBits` call's bitmap; `ToRgb()` decodes it as Windows does: 1, 4, 8, 16, 24 and 32 bits a pixel, run-length encoded 4 and 8 bits, either way up. | [pictures](format/pictures.md), [drawing them](rendering/shapes.md#pictures) |

### What the layout gives

| `ChartLayout` property | Holds |
|---|---|
| `Read` | the chart's groups as the program reads them (`ChartGroups`): the groups by id, the table of levels, the top group, each box's texts, the fields, the title's parts, the face map, the compiled templates and the pictures in boxes |
| `Groups` | the `GroupLayout` that laid them out, its groups as the program keeps them |
| `Result` | what laying out came to: `Done`, or the error the program stops opening the chart with |
| `Pages` | the pages across and down, the margins, the title's parts and the anchor the walk starts the top group at |
| `Boxes` | each box as the program draws it: its rectangle and the outline its border is drawn along; a silent position is the point its line meets |
| `Shapes`, `HiddenShapes` | each drawing shape's rectangle and outline, and whether it isn't drawn |
| `Connectors` | each connector's path |
| `Texts` | the text boxes' lines |

The page defaults to Letter in portrait, 1224 × 1584 view units. Pass another size to lay the chart out on a different page ([the page](rendering/page.md)).

A viewer that lays a chart out again, after an edit or on another page, can pass the layout before as `reuse`:

```csharp
layout = ChartLayout.Compute(chart, fonts, reuse: layout);
```

The new layout takes the old one's groups, entries, texts, field places, placements and text control, wherever they are the sizes it needs, and makes new ones where they aren't. It comes out the same as a layout made from nothing. The old layout is then marked `IsReused`: drawing it, or passing it as `reuse` again, throws, since its storage is now the new layout's.

### The layout engine

The types in `OrgPlusChartReader.Rendering.Layout` are public so that the tests can compare them with the program's own routines. They aren't part of the supported API, and change without notice: using one gives the diagnostic `OPX1000`, as do the members of `ChartLayout` that show them (`Read`, `Groups` and `Pages`). A project that needs them anyway turns it off with `<NoWarn>$(NoWarn);OPX1000</NoWarn>`. No other public member takes or returns one (`PublicApiTests`).

The layout is a port of the program's own routines, read from its decompiled code, and is in `Rendering/Layout`. [How the program goes through the groups](rendering/groups.md) describes them.

- `Contour` is the program's [contour](rendering/contours.md): a view over a span of `Step`s (a height and a reach), two `ContourSide`s of a header and *depth* + 7 steps, with the program's operations: `Start`, `Clearance`, `Merge`, `Clear`, `InsertStep`, `DropFirstStep` and `Outline`. It allocates nothing.
- `Group` is a group as the program keeps one: its boxes' `BoxEntry`s, its line `Segment`s and its contour.
- `GroupReader.Read` builds a chart's groups as the program's open does, into `ChartGroups`.
- `GroupLayout.Open` makes a layout of them with a text control that measures with a `FontCatalog`. `Size` is the [sizing](rendering/box-size.md#how-the-program-sizes-boxes): it shares widths and heights through `Levels`, the table of levels, and measures each box with `MeasureBox` from its `TemplateLayout` (its template, compiled by `TemplateLayout.Compile`, the program's [template compiler](format/records/0x0023-box-template.md#compiling)) and its texts. `LayOut` lays the chart out from its top group, each group by its style's routine: `Row` is the row routine and `Column` the column routine, which lays out each row of its boxes through `LayOutRows`, the group layout. Each lays out the groups below through `LayOutBelow`, which a test overrides to replay a recording. Where the program reads or writes a group's block past its entries, the layout does the same on an image of the block (`GroupLayout.Block.cs`).
- `TextCollection` is a box's texts, the fields' or the title's, kept as the program keeps them: one block of 31 slots ([a collection of texts](rendering/groups.md#reading-the-texts)). `Store` puts an object in a slot, in the old object's place, and `Fits` says whether the block would stay within 30,000 bytes. A `TextObject` is a view of one slot's object, and reads and writes its header, lines, runs and text in the block.
- `TextControl` is [the program's text control](rendering/text-control.md): `Load` takes a text object, or a text and its runs, and lays its lines out in the control's width, `Read` gives it back measured, in a new collection or in a slot of one (`Stored` says whether the control made an object and the collection took it), `FormatName` puts it through a [name format](format/name-formats.md) with its runs, and `LabelWidth` measures a field's label.
- `Pages.Settle` settles the pages as the program does after the layout ([the page](rendering/page.md#how-the-pages-are-settled)): the pages across and down, the margins, [fitting to pages](rendering/page.md#fitting-to-pages), the title's six parts (`Parts`) and the anchor (`AnchorX`, `AnchorY`). For a chart from another edition, `ChartLayout.Compute` first lays out the chart as it was before the conversion and passes its pages to `Settle`, which then runs [the one cycle](rendering/page.md#a-chart-from-another-edition) the program runs after converting. `ChartLayout.ShapeMoves` says how far each drawing shape was moved to keep it inside the margins, which the program saves.
- `GroupLayout.Walk` is the paint walk, and `ChartDrawing`'s group painters are the program's line painter and box painter.

### What the drawing gives

Each primitive is one of: a filled rectangle, polygon or rounded rectangle; a line or arc with its pen width, colour and clip; a rectangle's or polygon's outline; a string; a bitmap stretched over a rectangle; or a metafile played over one. A primitive may be clipped to a rectangle, and a shadow also has its box's rectangle cut out of what it draws.

### SVG

`WriteSvg` writes the same primitives as `Rasterize` paints, as SVG, in view units: the `viewBox` is every page across, and the document's size is the page's in inches, so it prints at the chart's size.

- Lines have round ends and joins, as GDI's pens do. A rectangle's outline is drawn inside its edges, as GDI's `Rectangle` draws it.
- Each string is an SVG `text` element, so it can be selected and searched. Each character is placed at its GDI advance from the one before, measured with the fonts given, so the text takes the same width as in the program's picture even where the viewer substitutes a font. The font family names the face the chart asks for, then the face the catalog used for it, when that differs. An underline is a rectangle at the font's underline position and thickness, as the rasteriser draws it.
- A bitmap is embedded as a PNG and stretched over its rectangle without smoothing, as `StretchDIBits` draws it.
- A metafile is a group (`class="metafile"`) of the shapes, text and bitmaps it draws ([metafiles](#metafiles)).
- Each clip rectangle is written once, as a `clipPath` after the drawing. A shadow's clip is the page with its box cut out.

It writes UTF-8 straight to the stream through a pooled buffer.

### Metafiles

`MetafilePlayer` plays a metafile picture into the PNG or the SVG, in the window the program plays it in ([shapes](rendering/shapes.md#pictures)). It draws:

- lines, polygons, polylines, sets of polygons, rectangles, rounded rectangles, ellipses, arcs, pies, chords and single pixels;
- `TextOut` and `ExtTextOut`, with their alignment, background, clip and advances, in the catalog's fonts;
- device-independent bitmaps copied or stretched, and `PatBlt` with a brush, black or white.

It keeps the pens, brushes and fonts the metafile makes, its window, its clip rectangle and its saved states. These differ from what GDI draws, and the program's own screen hasn't been compared, because the harness doesn't paint what a metafile draws:

- Pens are solid whatever their style, hatched brushes are solid, a pattern brush is grey and rotated text is level.
- The mapping mode, the viewport, regions, palettes, flood fills, escapes, device-dependent bitmaps and raster operations other than copying are passed over.

A damaged metafile draws as far as its records can be read.

### Fonts

`FontCatalog.Installed` finds the TrueType fonts on the computer. `new FontCatalog(directories)` finds them in the directories given instead.

| System | Where `Installed` looks |
|---|---|
| macOS | `/System/Library/Fonts/Supplemental`, `/Library/Fonts` and `/System/Library/Fonts` |
| Windows | The Fonts folder, then the user's own (`%LOCALAPPDATA%\Microsoft\Windows\Fonts`) |
| Linux | `/usr/share/fonts`, `/usr/local/share/fonts`, `~/.local/share/fonts` and `~/.fonts`, with their subdirectories |

A file is found by the name macOS, Windows or Linux's `ttf-mscorefonts-installer` gives it, in any case. When a family has no file:

- the Liberation font made to its widths stands in for Arial, Arial Narrow, Times New Roman or Courier New;
- Arial, or its stand-in, takes the place of any other family;
- with none of those either, `GetFace` throws a `FileNotFoundException` that says where it looked.

`MissingFamilies` lists the families without files of their own. The layout is only exact with the same fonts the program measured with. The goldens were measured with macOS's; the layout hasn't been compared with other versions of the fonts or with the Liberation fonts.

### What is covered

Every layout style the 1995 build lays out: the eight [Microsoft's edition offers](format/layout-styles.md) and all the [Org Plus layout styles](format/layout-styles.md#the-org-plus-styles), as the 1995 build lays them out, with drawing shapes, connectors, text shadows, style runs, rounded and octagonal boxes, anchored shapes and fitting to pages, and pictures, both bitmaps and [metafiles](#metafiles).

## Tools

**`OrgPlusChartDumper`** prints a file's records and fields, or draws it. Given a `.ORG` file it prints the header items and each record's fields.

```bash
dotnet run --project Explorer/OrgPlusChartDumper -- Samples/Lots.opx
```

```bash
dotnet run --project Explorer/OrgPlusChartDumper -- Samples/Lots.opx --png lots.png --dpi 144
```

```bash
dotnet run --project Explorer/OrgPlusChartDumper -- Samples/Lots.opx --svg lots.svg
```

It prints each record's `Properties`, so it follows the reader. Given `--opx out.opx`, a chart from another edition is written as the program converts it, and the program's message printed.

**`OrgPlusChartExplorer`** is a Windows Forms app that shows a file as a tree and diffs two files. Windows only.

## Tests

```bash
dotnet test Explorer/OrgPlusChartReader.Tests
```

| File | Checks |
|---|---|
| `OrganizationChartTests.cs` | the reader over every sample |
| `WriterTests.cs` | `ToBytes` writes every sample back byte for byte. Every settable property of every record in every sample, set to what it holds, changes no byte; set to another value, it reads back as that value, and set back, it restores the record. Also a changed text that resizes its record, and a removed section |
| `GeneratedSampleTests.cs` | the program-written samples in `Samples/Generated`, feature by feature, and the `.ORG` files the `Org/` samples were imported from |
| `OrgPlusChartTests.cs` | the `.ORG` reader, byte by byte |
| `ContourTests.cs` | each `Contour` operation against the program's routine, over the calls recorded in `Data/contours.json` (`python -m orgharness.contours`) |
| `RowTests.cs` | `GroupLayout.Row` against the program's row routine, over the calls recorded in `Data/rows.json.gz` (`python -m orgharness.rows`): every group block it touched, compared byte for byte |
| `ColumnTests.cs` | `GroupLayout.Column` against the program's column routine, over the calls recorded in `Data/columns.json.gz` (`python -m orgharness.columns`), the rows and groups below it lays out taken from the recording |
| `OpenedTests.cs` | `GroupReader` against the program's open, over the charts recorded in `Data/opened.json.gz` (`python -m orgharness.opened`): every group block, the table of levels, each box's texts, the fields, the title, the face map and the sizing driver's blank text as the open first sized the boxes, and then every group and the table of levels after the open's sizing and after its layout, sized and laid out from the file, compared byte for byte; and then `GroupLayout.Walk`, the paint walk, against every call the program's walk made of its line and box painters, with each group's origin, when it drew the whole chart and four areas that cut through it. `MatchesTheProgramOnFuzzedCharts` does the same for the 600 charts in `Data/opened-fuzz.json.gz` (`python -m orgharness.opened fuzz`, recorded with `--embed`, which keeps each chart's bytes). `ORGPLUS_OPENED` names another recording, and `ORGPLUS_SHOW` how many differing charts to list |
| `PagesTests.cs` | `Pages` on a chart the program never finishes opening: a title part of negative width |
| `GroupReaderTests.cs` | `GroupReader` on charts made by editing `Samples/Lots.opx`'s records: faces that aren't installed, the character set before a face, and the sizing driver's blank |
| `PassTests.cs` | `GroupLayout.LayOut` against the top of the program's layout, over the calls recorded in `Data/passes.json.gz` (`python -m orgharness.passes`), each box's measure taken from the recording: the groups and the table of levels compared byte for byte |
| `SizingTests.cs` | `GroupLayout.Size` against the program's sizing driver, over the calls recorded in `Data/sizing.json.gz` (`python -m orgharness.sizing`), each box's measure taken from the recording: the groups and the table of levels compared byte for byte |
| `MeasureTests.cs` | `GroupLayout.MeasureBox` against the program's box measure, over the calls recorded in `Data/measures.json.gz` (`python -m orgharness.measures`), twice: with the text control's results and the labels' widths taken from the recording, and with `TextControl` set up as the program's control was. The group, the table of levels, the template, the box's texts, each text measure and each label's width compared byte for byte, the fonts' handles only as present or not |
| `TemplateTests.cs` | `TemplateLayout.Compile` against the program's template compiler, over the templates recorded in `Data/templates.json.gz` (`python -m orgharness.templates`): the compiled block and its copy without picture fields, and the templates the program crashes on |
| `TextControlTests.cs` | `TextControl` against the program's text control, over the sequences of messages recorded in `Data/textcontrol.json.gz` (`python -m orgharness.textcontrol --names`): each replayed on a control in the program's state, and the object it gives back compared byte for byte, the fonts' handles only as present or not. The name formatter's sequences cover 91 names in every format |
| `Blocks.cs` | Reads and writes a `Group` as the program's group block, and the table of levels, a compiled template and a collection of text objects as the program keeps them, and names the field at an offset, for those tests |
| `LayoutTests.cs` | the layout and drawing against what the program prints (`Data/layouts.json`, [the goldens](rendering/README.md#the-goldens)): every line, fill, outline and string. `GroupPicture_MatchesTheProgram` also checks the anchor against the one the program's walk started at (`Data/opened.json.gz`) |
| `PaintedTests.cs` | the group painters against charts the program printed after `python -m orgharness.painted` changed their groups' drawing at random as the print's first walk started (`Data/painted.json.gz`): each chart is laid out, its group blocks are replaced by the ones the walk found, and the drawing is compared as `GroupPicture_MatchesTheProgram` compares it. 60 of the cases are charts of random texts from `Data/opened-fuzz.json.gz`, kept in their cases, for the text painter. `ORGPLUS_PAINTED` names another recording, `ORGPLUS_PAINTED_ONLY` runs one case and `ORGPLUS_SHOW` sets how many differences to list |
| `RasterTests.cs` | the rasteriser's rules on known pixels |
| `FontCatalogTests.cs` | each system's names for the font files, the stand-ins, and the error when there are no fonts |
| `PublicApiTests.cs` | the layout engine's types are marked experimental, and no supported member shows one |
| `SvgTests.cs` | every chart's SVG is well-formed and has an element for each primitive; text at its advances, clips, and embedded pictures |
| `TextImportTests.cs` | `OrgPlusText` and `OrgPlusTextImport`: the reading rules byte by byte, the tree rules, the 13 samples in `Samples/Generated/TextImport` against the charts the program saved, and, when `ORGPLUS_TEXT_CORPUS` names a folder `Harness/orgharness/textcorpus.py` filled, a random corpus |
| `WindowsCollationTests.cs` | `WindowsCollation` against the `CompareStringA` results Wine's tests check on Windows, and names that compare equal or not |
| `OrgImportTests.cs` | `OrgPlusImport` against the program, record by record: the 42 `.ORG` samples in `Samples/Generated/Org` beside the charts the program saved, the import rules case by case, and, when `ORGPLUS_ORG_CORPUS` names a folder `Harness/orgharness/orgcorpus.py` filled, a random corpus |
| `OtherEditionTests.cs` | `OtherEditionConversion` against the program, record by record: each sample in `Samples/Generated/Edition`, a program-written chart marked as another edition's and saved by the program, beside the conversion of the same bytes and its message |
| `CorpusTests.cs` | the whole picture, as `LayoutTests` compares it, over a corpus too large for the repository; it runs only when `ORGPLUS_CORPUS` names the folder. `ORGPLUS_CORPUS_REPORT` names a file to list every differing chart in, and `ORGPLUS_CORPUS_ALL=1` lists each one's every differing primitive rather than the first two. `CorpusGroups_MatchTheProgram` compares the group painters' drawing in the same way, when `ORGPLUS_OPENED` also names a recording of the corpus's walk anchors. `Corpus_IsWrittenBackAsItWasRead` writes every chart in it back and compares the bytes |

The samples sit in a synced folder that makes "Name 2.ext" copies; the tests skip those.

### How closely the renderer matches

`LayoutTests` compares the renderer with the goldens, which hold every primitive the program printed, with its pen, brush or font, for the whole of each chart. The renderer matches the program exactly on every chart in them, on four counts:

- **Box outlines.** Every outline it computes is printed, as a rectangle or as four lines, and every rectangle printed is a box or a drop shadow.
- **Connecting lines.** Every line printed that isn't the edge of a rectangle, with its pen's width and colour.
- **Text.** Every string, at its position, in its font and colour.
- **The whole picture.** Every fill with its colour, every arrowhead, every rounded rectangle and arc, every line (borders, double borders, dashes and dots, stepped shadows, connecting lines, connectors and drawn lines) with its width, colour and clip, every string, every picture's frame, and every bitmap with its place, its size and a digest of its pixels as Windows decodes them.

The first two leave out shaped boxes, whose outlines aren't rectangles. The program's primitives are compared as a set: the drawing order was read from the program but isn't compared.

**The corpus.** `Harness/.cache/corpus` holds about 13,900 charts the harness built (sweeps of tree shapes, styles, borders, pens and shadows, the probes behind each finding in `docs/rendering`, about 4,200 with hidden boxes in `probes/hidden` and about 1,000 mixing the Org Plus styles in `probes/mixed`), each with the program's printed picture beside it as `name.opx.json`, and the scripts that made them. It isn't in the repository: it is 117 MB, and any of it can be made again with `orgharness.trees` and `orgharness.goldens`. Every chart in it matches. Run it after any change to the layout:

```bash
ORGPLUS_CORPUS=$PWD/Harness/.cache/corpus dotnet test Explorer/OrgPlusChartReader.Tests --filter CorpusTests
```

Pixels aren't compared with Windows ([rasterising](rendering/rasterising.md)).

## Performance

Release build, Apple M4. Timings vary by about a quarter from run to run. `Explorer/OrgPlusChartReader.Benchmarks` measures each step:

```bash
dotnet run -c Release --project Explorer/OrgPlusChartReader.Benchmarks -- --filter "*PipelineBenchmarks*"
```

Over all the samples the program opens, a chart takes about 9 µs to parse, 6 µs to build the `Chart`, 20 µs to lay out (allocating 22 KB) and 3 µs to list the drawing's primitives.

Painting a sample at 96 dpi takes about 0.5 ms and allocates its picture, about 3.7 MB for a page. Writing it as SVG takes about 7 µs and allocates about 2.7 KB, most of it for the pictures it embeds.

Reading a chart allocates about 20 KB on average: one copy of the file, and an object for each record, whose payload is a slice of that copy. Building the `Chart` allocates about 21 KB.

On the largest charts the program opens, built record by record (`SyntheticCharts`): one more box down a column or stack, or one more level of the chain, and the program refuses the chart as [too large](format/reading.md#maximum-chart-size).

| Chart | Parse | `Chart` | Layout | Drawing |
|---|---|---|---|---|
| 373 boxes: a row of 12, each over a column of 30 | 0.30 ms | 0.21 ms | 0.7 ms (0.65 MB) | 0.10 ms |
| 433 boxes: a row of 12, each over a stack of 35 | 0.43 ms | 0.28 ms | 0.8 ms (0.75 MB) | 0.03 ms |
| a chain 24 deep | 0.02 ms | 0.02 ms | 0.05 ms (0.16 MB) | 0.01 ms |

The layout's times are estimates, and its allocations are exact. The times were measured while the machine was busy with other work, by running two builds in turn and taking the best of several rounds; an idle machine's times were then scaled by the ratio between them. Keeping each box's texts in one block took the same time as the build before it, within the runs' spread of about a fifth.

The layout's time goes mostly to reading the groups, which builds each box's text objects, and to sizing, which measures each text once through the text control. Laying out the groups takes 31 µs of the 373-box chart's time. To keep allocation down:

- the reader rents its 29 KB text buffer (the program's `0x7200` bytes) from the shared pool instead of making one for each chart;
- the readers walk each section's records as a span, choose the records they want by id before testing their type, and flatten a box's sections into lists they keep between boxes;
- each box's texts are one block, as the program keeps them, built in a pooled 30,000-byte block and copied out at their size;
- the sizing stores a text's measure in its slot, in place of the text, moving the objects after it only when the sizes differ;
- the text control keeps the font it found for each face, height and style.

What a new layout still allocates is its model: each box's block of texts (about 210 bytes a field and a 172-byte header), an entry (about 260 bytes) and the field places for each box, and the placements it returns. A layout that [reuses](#what-the-layout-gives) the one before keeps that model and allocates little more than the reader's lists and the group objects themselves:

| Chart | New layout | Reused |
|---|---|---|
| a sample, on average | 22 KB | 8.5 KB |
| 373 boxes in columns | 0.65 MB | 21 KB |
| 433 boxes in stacks | 0.75 MB | 21 KB |
| a chain 24 deep | 0.16 MB | 27 KB |

It takes the same time as a new layout, or up to a fifth less on the large charts. To make that possible, a group's contour may be kept in a longer array than its depth needs: `Group.ContourSlots` says how many of `ContourSteps` it takes.

## Releasing

Pushing a version tag such as `v0.1.0` runs [`release.yml`](../.github/workflows/release.yml). It runs the font and public API tests on Linux, packs the library with the tag's version, and publishes the package and its symbols to NuGet with [Trusted Publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing), so no API key is stored. It needs a Trusted Publishing policy on nuget.org for this repository and `release.yml`, and the repository secret `NUGET_USER` set to the nuget.org account name.

The release doesn't run the tests that need macOS's fonts, because GitHub's macOS runners can take too long to come free. Check that the Tests workflow has passed on master before pushing the tag:

```bash
git tag v0.1.0 origin/master && git push origin v0.1.0
```

A version can't be replaced or deleted once it is published, only hidden. The version in the project file is the one `dotnet pack` gives a package built by hand.

## The Swift reader

[`Sources`](../Sources) holds the original Swift reader. It builds, but isn't kept in step with the C# one and doesn't render.
