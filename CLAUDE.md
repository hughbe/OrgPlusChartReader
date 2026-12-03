# OrgPlusChartReader

Reverse-engineering the `.opx` / `.ops` chart format of Microsoft Organization Chart 2.0, the Office add-in built on Banner Blue's Org Plus, and reading it in C# (and, originally, Swift).

## Aims

Everything here serves three aims:

1. document the file format completely, in `Notes.md`, and how the program lays out and draws a chart, in `Display.md`;
2. read and write files ourselves, fast, in C# (`Explorer/OrgPlusChartReader`);
3. eventually display charts.

The harness (`Harness/`, an emulation of the 1995 `ORGCHART.EXE`) exists to make these easier. Prioritise work by what it does for them.

## A finding isn't finished until it reaches every layer

When an experiment settles something, carry it through in the same round:

- `Notes.md`: the file format spec, with ✅ (confirmed), 🟡 (probable) and ❓ (unknown) markers. Layout and drawing findings go in `Display.md` instead, with the same markers; `Notes.md` only links to it;
- a harness test that reruns the experiment (`Harness/tests/test_findings.py`);
- the C# reader: decode the field and give it its real name, replacing any `Unknown*`;
- C# tests: byte-level tests, and tests against `Samples/Generated` where a program-written sample shows the feature (`GeneratedSampleTests.cs`);
- the dumper (`Explorer/OrgPlusChartDumper`), which describes records by reflection and so mostly follows the reader.

Prefer the program's own behaviour as ground truth: make samples with its menus, dialogs, mouse and clipboard through `orgharness.generate`, and keep them in `Samples/Generated` with the manifest. When no menu makes a record, a recipe may add it with `edits` before the program opens and saves the chart.

## The C# API is pre-release

Rename or remove public API freely when a finding names a field or shows it unused. Don't keep old names as aliases.

## Layout

| Path | What |
|---|---|
| `Notes.md` | The format specification: physical layout (§2), logical structure (§3), every record (§4), enumerations (§5), quirks (§6), open questions (§7) and how it was worked out (§8) |
| `Display.md` | How the program lays out and draws a chart: page, text measurement, box sizes, shadows, rows, levels, other styles, lines, drawing, and the C# renderer |
| `Explorer/OrgPlusChartReader` | The C# reader (.NET Standard 2.0). `OrganizationChartRecord.Create` maps each record id to a class in `Records/`; sections are `OrganizationChartSubstream`s. `Rendering/` holds the chart model, GDI-compatible text measurement, the layout and a rasteriser that draws the result to PNG |
| `Explorer/OrgPlusChartReader.Tests` | xUnit tests (.NET 9). `OrganizationChartTests.cs` runs over every sample; `GeneratedSampleTests.cs` checks the program-written samples; `LayoutTests.cs` checks the layout against what the program prints (`Data/layouts.json`) |
| `Explorer/OrgPlusChartDumper` | Prints a file's records and fields |
| `Explorer/OrgPlusChartExplorer` | Windows Forms viewer and differ (Windows only) |
| `Sources`, `Tests` | The original Swift reader and its tests. Not kept in step with the C# reader |
| `Harness` | Python tools that emulate the original program to run experiments; see `Harness/README.md` |
| `Samples` | Sample charts. Most were saved by a later build than the emulated one; `Samples/OPS` holds a style file |
| `Samples/Generated` | Charts written by the emulated 1995 program, one feature each, with `manifest.json` saying how |
| `Samples/msoc2.exe` | The installer the harness extracts `ORGCHART.EXE` and `TEMPLATE.MSO` from |

## The format in brief

Details and evidence are in `Notes.md`.

- A file is the signature `UOCF`, then items, then a 14-byte footer record `0x0FFF` holding checksums of everything before it.
- A record is a `u16` id and a `u16` length, then the payload. A length of `0xFFFF` is followed by a `u32` length.
- Ids `0x4000`–`0x5FFF` open sections and `0x6000`–`0x7FFF` close them (start id + `0x2000`); these markers have no length. Sections nest.
- Little-endian throughout. Measurements are in 1/144 inch (VIEWUNITS, record `0x0021`).
- Most colours are stored red, **blue**, green, flag (RBG4); text colours are red, green, blue (RGB4).
- Many records are only written by the program (the samples never show them). `Notes.md` §4.1 lists every record and where it may appear.

## The harness

- It runs `ORGCHART.EXE` in Unicorn with Python stubs for every Win32 import, so it can open, draw, print (to a metafile) and save charts headless, and be driven through its menus, dialogs, mouse and clipboard.
- Text is measured with the TrueType fonts in macOS's `/System/Library/Fonts/Supplemental`, so the harness needs macOS for faithful text layout. It also needs `cabextract` (Homebrew).
- `orgharness.probes.ReadTrace` taints each byte of the file and reports which code uses it; `run sweep --effects` tries every value of a field and reports what changes; `orgharness.disasm` disassembles the program with its imports and exports named.
- `orgharness.trees` builds a chart of any tree shape record by record, and `orgharness.scene` reads the program's printed picture back as boxes, lines and text in view units: together they measure layout rules (`Display.md`). `orgharness.svg` draws a chart as the program prints it, and `orgharness.goldens` records what it prints for every sample, every page of it, as the renderer's test data. `emu.watch_writes` finds the code that sets a field, including through stubs such as `SetRect`.
- Each emulated call has an instruction budget (200 million by default, shared by nested calls), so a chart that sends the program into a loop ends with an `EmuError` instead of hanging.

## Working in this repo

- Ask before committing or pushing.
- The repository is in a synced folder that makes "Name 2.ext" copies of files, including inside `bin`, `out` and `.git`. Stage files by path rather than with `git add -A`, check `git status` for such copies before committing, and don't commit them. The C# tests skip such copies when they discover samples.
- Delete files with literal paths, not paths built from shell variables.

## Commands

```bash
cd Harness && .venv/bin/python -m pytest -q          # harness tests, about 2.5 minutes
dotnet test Explorer/OrgPlusChartReader.Tests          # C# tests
dotnet run --project Explorer/OrgPlusChartDumper -- Samples/Lots.opx
dotnet run --project Explorer/OrgPlusChartDumper -- Samples/Lots.opx --png lots.png
cd Harness && .venv/bin/python -m orgharness.generate ../Samples/Generated --only Picture
cd Harness && .venv/bin/python -m orgharness.run open ../Samples/Lots.opx
```

Harness setup is in `Harness/README.md`: `brew install cabextract`, a venv with `requirements.txt`, then the first run extracts the program into `Harness/.cache`.
