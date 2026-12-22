# OrgPlusChartReader

Reverse-engineering the `.opx` / `.ops` chart format of Microsoft Organization Chart 2.0, the Office add-in built on Banner Blue's Org Plus, and reading it in C# (and, originally, Swift).

## Aims

Everything here serves three aims:

1. document the file format completely, and how the program lays out and draws a chart, in `docs/`;
2. read and write files ourselves, fast, in C# (`Explorer/OrgPlusChartReader`);
3. eventually display charts.

The harness (`Harness/`, which runs the 1995 `ORGCHART.EXE` on the WindowsHarness library in `../WindowsHarness`) exists to make these easier. Prioritise work by what it does for them.

## A finding isn't finished until it reaches every layer

When an experiment settles something, carry it through in the same round:

- the docs: a format finding goes on its record's page (`docs/format/records/`), a layout or drawing finding on its rendering page (`docs/rendering/`). State the rule in the body and put the address, trace or measurement in the page's **Evidence** section. A difference between programs goes in the page's **Versions** section and `docs/format/versions.md`. Remove what the finding settles from `docs/reverse-engineering/open-questions.md`;
- a harness test that reruns the experiment (`Harness/tests/test_findings.py`);
- the C# reader: decode the field and give it its real name, replacing any `Unknown*`;
- C# tests: byte-level tests, and tests against `Samples/Generated` where a program-written sample shows the feature (`GeneratedSampleTests.cs`);
- the dumper (`Explorer/OrgPlusChartDumper`), which prints each record's `Properties` and so mostly follows the reader.

Prefer the program's own behaviour as ground truth: make samples with its menus, dialogs, mouse and clipboard through `orgharness.generate`, and keep them in `Samples/Generated` with the manifest. When no menu makes a record, a recipe may add it with `edits` before the program opens and saves the chart.

## Writing the docs

- A statement is confirmed unless it is marked 🟡 (probable) or ❓ (unknown). There is no mark for confirmed.
- Say which program a statement is about when it isn't the 1995 build: "the 1995 build" (the emulated `ORGCHART.EXE`), "the later build" (which saved most of `Samples`, and has never been run), "Org Plus for Windows 3.0" (Banner Blue's `OPW.EXE`, which the harness also runs: `orgharness.opw`) or "Org Plus" (Banner Blue's full product in general).
- A record page keeps the fixed order: summary table, Layout, what the fields mean, Reading, Versions, Evidence.
- Keep the body to the rule. Addresses, traces and measurements go under Evidence; routines are also indexed in `docs/reverse-engineering/program.md`.
- Code comments cite a page by path, such as `docs/rendering/columns.md`.

## The C# API is pre-release

Rename or remove public API freely when a finding names a field or shows it unused. Don't keep old names as aliases.

The library is packed as the NuGet package `OrgPlusChartReader`; its version is in the project file and its README beside it. A new public type in `OrgPlusChartReader.Rendering.Layout` is marked `[Experimental(LayoutEngine.DiagnosticId, ...)]`, and no supported member takes or returns one (`PublicApiTests`).

## Layout

| Path | What |
|---|---|
| `docs/README.md` | Where the documentation starts, and its conventions |
| `docs/format` | The file format: container, structure, layout styles, name formats, pictures, clipboard, reading hazards, `versions.md` (what differs between programs), `org.md` (the older `.ORG` format), `property-stream.md` (OrgPlus 5's own form) and `embedding.md` (charts inside Office documents) |
| `docs/format/records` | One page per record or record family, named `0xNNNN-name.md`; `README.md` indexes them |
| `docs/rendering` | How the program lays out and draws a chart, one page per step |
| `docs/writing.md`, `docs/library.md` | Rules for a writer; the C# API, tools and tests |
| `docs/editing.md` | How the program's tools, menus and mouse change a chart, which the C# editing API (`Explorer/OrgPlusChartReader/Editing`) follows |
| `docs/reverse-engineering` | Methods, the program's routines by address (`program.md`), and `open-questions.md` |
| `Explorer/OrgPlusChartReader` | The C# reader and writer (.NET 10). `OrganizationChartRecord.Create` maps each record id to a class in `Records/`; sections are `OrganizationChartSubstream`s. A record's properties read and write its payload; most are partial properties with a field attribute (`RecordFields.cs`) whose code `OrgPlusChartReader.Generators` writes. `Rendering/` holds the chart model, GDI-compatible text measurement, the layout, a rasteriser that draws the result to PNG and `ChartSvg`, which writes it as SVG |
| `Explorer/OrgPlusChartReader.Tests` | xUnit tests (.NET 10). `OrganizationChartTests.cs` runs over every sample; `GeneratedSampleTests.cs` checks the program-written samples; `LayoutTests.cs` checks the layout against what the program prints (`Data/layouts.json`) |
| `Explorer/OrgPlusChartDumper` | Prints a file's records and fields |
| `Explorer/OrgPlusChartExplorer` | Windows Forms viewer and differ (Windows only) |
| `Sources`, `Tests` | The original Swift reader and its tests. Not kept in step with the C# reader |
| `Harness` | Python tools (`orgharness`) that run the original program to run experiments, on the WindowsHarness library; see `Harness/README.md` |
| `Samples` | Sample charts. Most were saved by a later build than the emulated one; `Samples/OPS` holds a style file |
| `Samples/Generated` | Charts written by the emulated 1995 program, one feature each, with `manifest.json` saying how |
| `Samples/msoc2.exe` | The installer the harness extracts `ORGCHART.EXE` and `TEMPLATE.MSO` from |

## The format in brief

Details and evidence are in `docs/format`.

- A file is the signature `UOCF`, then items, then a 14-byte footer record `0x0FFF` holding checksums of everything before it.
- A record is a `u16` id and a `u16` length, then the payload. A length of `0xFFFF` is followed by a `u32` length.
- Ids `0x4000`–`0x5FFF` open sections and `0x6000`–`0x7FFF` close them (start id + `0x2000`); these markers have no length. Sections nest.
- Little-endian throughout. Measurements are in 1/144 inch (VIEWUNITS, record `0x0021`).
- Most colours are stored red, **blue**, green, flag (RBG4); text colours are red, green, blue (RGB4).
- Many records are only written by the program (the samples never show them). `docs/format/records/README.md` lists every record and where it may appear.

## The harness

- The emulator and its Windows (Win32 and Win16 stubs, GDI, fonts, dialogs, MAPI, COM) are a library of their own, [WindowsHarness](https://github.com/hughbe/WindowsHarness) (the `windowsharness` package), cloned next to this repository. `Harness/orgharness` holds what is about Org Chart: the driver (`app`), the sample generator, the probes, Org Plus 3.0, and the findings tests. A change to the emulation goes in WindowsHarness, with its own tests there.
- It runs `ORGCHART.EXE` in Unicorn with Python stubs for every Win32 import, so it can open, draw, print (to a metafile) and save charts headless, and be driven through its menus, dialogs, mouse and clipboard.
- `windowsharness.win16` runs 16-bit programs the same way: `orgharness.opw` boots Org Plus for Windows 3.0's `OPW.EXE` from its disc, opens and saves charts in it, and drives its menus and dialogs (Define Labels and its formula options, for instance).
- Text is measured with the TrueType fonts in macOS's `/System/Library/Fonts/Supplemental`, so the harness needs macOS for faithful text layout. It also needs `cabextract` (Homebrew).
- `orgharness.probes.ReadTrace` taints each byte of the file and reports which code uses it; `run sweep --effects` tries every value of a field and reports what changes; `windowsharness.disasm` disassembles the program with its imports and exports named.
- `orgharness.trees` builds a chart of any tree shape record by record, and `orgharness.scene` reads the program's printed picture back as boxes, lines and text in view units: together they measure layout rules (`docs/rendering`). `orgharness.svg` draws a chart as the program prints it, and `orgharness.goldens` records what it prints for every sample, every page of it, as the renderer's test data. `emu.watch_writes` finds the code that sets a field, including through stubs such as `SetRect`.
- Each emulated call has a budget, counted in blocks of code (40 million by default, about 200 million instructions, shared by nested calls; `OrgChart` allows 100 million; `windowsharness.budget`), so a chart that sends the program into a loop ends with an `EmuError` instead of hanging. It needs a C compiler (`cc`) for speed.

## Working in this repo

- Ask before committing or pushing.
- The repository is in a synced folder that makes "Name 2.ext" copies of files, including inside `bin`, `out` and `.git`. Stage files by path rather than with `git add -A`, check `git status` for such copies before committing, and don't commit them. The C# tests skip such copies when they discover samples.
- Delete files with literal paths, not paths built from shell variables.

## Commands

```bash
cd Harness && .venv/bin/python -m pytest -q          # harness tests, about 2.5 minutes
dotnet test Explorer/OrgPlusChartReader.Tests          # C# tests
ORGPLUS_CORPUS=$PWD/Harness/.cache/corpus dotnet test Explorer/OrgPlusChartReader.Tests --filter CorpusTests   # layout against ~13,900 charts
dotnet pack Explorer/OrgPlusChartReader -c Release -o out    # the NuGet package
dotnet run --project Explorer/OrgPlusChartDumper -- Samples/Lots.opx
dotnet run --project Explorer/OrgPlusChartDumper -- Samples/Lots.opx --png lots.png
dotnet run --project Explorer/OrgPlusChartDumper -- Samples/Lots.opx --svg lots.svg
cd Harness && .venv/bin/python -m orgharness.generate ../Samples/Generated --only Picture
cd Harness && .venv/bin/python -m orgharness.run open ../Samples/Lots.opx
```

Harness setup is in `Harness/README.md`: `brew install cabextract`, [WindowsHarness](https://github.com/hughbe/WindowsHarness) cloned next to this repository, a venv with `requirements.txt` (which installs WindowsHarness from `../../WindowsHarness`); the first run extracts the program into WindowsHarness's `.cache`.
