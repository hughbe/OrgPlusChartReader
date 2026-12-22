# OrgPlusChartReader

Documentation of the `.opx` / `.ops` organization chart format, and a C# library that reads and renders it.

The format belongs to Microsoft Organization Chart 2.0, the Office add-in built on Banner Blue's Org Plus. It was never published. Everything here was worked out from sample files and from the 1995 program itself.

## Documentation

Start at [docs](docs/README.md).

| To | Read |
|---|---|
| read a file | [the format](docs/format/README.md), then [the records](docs/format/records/README.md) |
| draw a chart | [rendering](docs/rendering/README.md) |
| write a file | [writing](docs/writing.md) |
| use the C# library | [the library](docs/library.md) |
| know how a rule was found, or find more | [reverse engineering](docs/reverse-engineering/README.md) |
| know what differs between programs and versions | [versions](docs/format/versions.md) |

## What is here

| Path | What |
|---|---|
| [`docs`](docs/README.md) | The documentation |
| [`Explorer/OrgPlusChartReader`](Explorer/OrgPlusChartReader) | The C# library (.NET 10): reads a file, writes it back, lays the chart out and draws it to PNG or SVG |
| [`Explorer/OrgPlusChartDumper`](Explorer/OrgPlusChartDumper) | Prints a file's records and fields, or draws it |
| [`Explorer/OrgPlusChartExplorer`](Explorer/OrgPlusChartExplorer) | A Windows Forms viewer and differ (Windows only) |
| [`Harness`](Harness/README.md) | Python tools that run the original program in an emulator, to experiment on it |
| [`Samples`](Samples) | Sample charts; [`Samples/Generated`](Samples/Generated/README.md) holds charts the original program wrote in the harness |
| [`Sources`](Sources), [`Tests`](Tests) | The original Swift reader. It builds, but isn't kept in step with the C# one and doesn't render. |

## Quick start

```csharp
using OrgPlusChartReader;
using OrgPlusChartReader.Rendering;

var chart = OrganizationChart.Open("chart.opx");   // or an .ORG file, or a document with a chart in it

foreach (var record in chart.Records)
{
    Console.WriteLine(record.Id);
}

var drawing = ChartLayout.Compute(chart, FontCatalog.Installed).Draw();
File.WriteAllBytes("chart.png", drawing.ToPng(dpi: 96));
File.WriteAllText("chart.svg", drawing.ToSvg());
```

[The library](docs/library.md) has the rest.

```bash
dotnet run --project Explorer/OrgPlusChartDumper -- Samples/Lots.opx
```

```bash
dotnet run --project Explorer/OrgPlusChartDumper -- Samples/Lots.opx --png lots.png
```

```bash
dotnet run --project Explorer/OrgPlusChartDumper -- Samples/Lots.opx --svg lots.svg
```

```bash
dotnet test Explorer/OrgPlusChartReader.Tests
```

## Swift

```swift
.package(url: "https://github.com/hughbe/OrgPlusChartReader", from: "1.0.0"),
```

```swift
import OrgPlusChartReader

let data = try Data(contentsOf: URL(fileURLWithPath: "chart.opx"))
let chart = try OrganizationChart(data: data)
print(chart.records)
```

The Swift tests need XCTest (a full Xcode install on macOS): `swift test`.

## Licence

[MIT](LICENSE). The licence covers this project's own code, documentation and generated samples. It doesn't cover Microsoft's installer (`Samples/msoc2.exe`) or the sample charts other people made.
