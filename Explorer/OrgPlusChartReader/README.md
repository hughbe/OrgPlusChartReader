# OrgPlusChartReader

Reads, writes, edits and draws the `.opx` and `.ops` charts of Microsoft Organization Chart 2.0, the Office add-in built on Banner Blue's Org Plus.

```csharp
using OrgPlusChartReader;
using OrgPlusChartReader.Rendering;

var chart   = OrganizationChart.Open("chart.opx");
var drawing = ChartLayout.Compute(chart, FontCatalog.Installed).Draw();

File.WriteAllBytes("chart.png", drawing.ToPng(dpi: 96));
File.WriteAllText("chart.svg", drawing.ToSvg());
```

`OrganizationChart.Open` also opens an Org Plus `.ORG` chart, or the first chart inside a Word, Excel or PowerPoint document.

## Editing

The edits do what the 1995 program's tools and menus do, and `ProgramSave.Apply` makes the changes that program makes when it saves:

```csharp
var chart = OrganizationChart.New();
var top   = chart.TopBox!;
top.Name  = "Ann Lee";

var bob   = top.AddSubordinate();
bob.Name  = "Bob";
bob.Title = "Sales";

ProgramSave.Apply(chart, FontCatalog.Installed);
chart.Save("edited.opx");
```

## Fonts

The layout measures text with the TrueType fonts on the computer. `FontCatalog.Installed` finds them on Windows, macOS and Linux, and `new FontCatalog(directory)` reads them from a directory. The program was made for Microsoft's core fonts, such as Arial and Times New Roman. Windows and macOS have them. On Linux, install the `ttf-mscorefonts-installer` package or the Liberation fonts. `FontCatalog.Installed.MissingFamilies` lists the families that weren't found, and a chart that uses one of them won't be laid out exactly as the program lays it out.

## What isn't supported

- OrgPlus 5's own charts can be read (`OrgPlus5Document`), but not written or drawn.
- The types in `OrgPlusChartReader.Rendering.Layout` are the layout engine's internals. They change without notice, so using them gives the diagnostic `OPX1000`.
- Before version 1.0, any release may rename or remove public names.

The [documentation](https://github.com/hughbe/OrgPlusChartReader/blob/master/docs/README.md) describes the library, the file format and how the program draws a chart.

The library is under the MIT licence. It isn't made or endorsed by Microsoft or the makers of Org Plus.
