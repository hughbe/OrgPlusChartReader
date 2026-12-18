# Reverse engineering

How the format and the layout rules were found, and how to find more.

| Page | |
|---|---|
| this page | the sources, the methods, and the routine for recording a finding |
| [The program](program.md) | the 1995 build's internals: routines by address, flags, object classes, properties, commands |
| [Open questions](open-questions.md) | what isn't known, and what would settle it |
| [`Harness/README.md`](../../Harness/README.md) | how to use the tools |

## The sources

| Source | What it is |
|---|---|
| **The samples** | About 100 files in `Samples`, saved by the later build, plus one style file. |
| **The program** | The 1995 build of `ORGCHART.EXE`. `Samples/msoc2.exe` is its installer, which holds a CAB archive; `OFFICE1.CAB` in it holds `ORGCHART.EXE` and `TEMPLATE.MSO`, the chart new charts start from. |
| **Program-written samples** | `Samples/Generated`: charts the 1995 build wrote in the harness, each with one feature applied through its own menus, dialogs, mouse and clipboard. `manifest.json` says how each was made. |
| **The help file** | `ORGCHART.HLP`, decompressed. It describes Microsoft's edition and what it drops from an Org Plus chart. |

[Versions](../format/versions.md) says which program each source speaks for.

## Recording a finding

A finding isn't finished until it reaches every layer:

1. **The documentation.** The record's page for a format finding, or the rendering page for a layout or drawing one. State the rule in the body, and put the address, trace or measurement in the page's **Evidence** section. Mark it 🟡 or ❓ if it isn't confirmed. Say which program it is about, and add to the page's **Versions** section if it differs between them.
2. **A harness test** that reruns the experiment: `Harness/tests/test_findings.py`.
3. **The C# reader.** Decode the field and give it its real name.
4. **C# tests.** A byte-level test, and a test against `Samples/Generated` where a program-written sample shows the feature.
5. **[Open questions](open-questions.md).** Remove what the finding settles.

Prefer the program's own behaviour as ground truth. Make a sample with its menus, dialogs, mouse and clipboard through `orgharness.generate`, and keep it in `Samples/Generated` with the manifest. When no menu makes a record, a recipe may add it with `edits` before the program opens and saves the chart.

## The methods

### From the files alone

1. **Parse every sample** into a tree, and tabulate each record id's length, parent section and distinct values.
2. **Diff samples that differ by one change** in the interface. `Shadow/*.opx` against `Layout/OneBox.opx` isolated the shadow type and offsets.
3. **Treat a checksum as a black box.** Pairs of files that differ by one byte showed the footer's second word changing by `rol16(old ^ new, distance from the footer)`: the signature of a rotate-and-XOR checksum.

### From the program's code

The program exports 127 function names, `OEMSaveChart` and `OEMOpenChart` among them, and its save code is unoptimised.

4. **Find the record writer.** Every record goes through one routine. Listing its call sites gives every record the program can write, and following each call shows where each field comes from.
5. **Find the record reader.** `OEMOpenChart` leads to the header check, the checksum check, and a record-header reader shared by 21 reader functions. The ids each reader compares against, and the error message each check raises, gave the validation rules, the extended length, VIEWUNITS, the character set and the original terminology.
6. **Read the open path record by record.** Each section reader's dispatch on the record id gives [the ids it handles](../format/records/README.md#what-each-section-reader-handles). Each record decoder's offsets give the fields that are ignored on read.
7. **Read the conversion routine.** It builds its message from a run of string resources. Pairing each string with the condition that selects it named several fields: hidden boxes and branches, field labels, wrapping, box size, spacing, lines inside boxes, titles and footers.
8. **Dump the jump tables**: the two layout-style tables, and the border-style and shadow-summary tables in the border reader.
9. **Trace the layout code.** The two layout routines were searched for every use of the group and box fields that `0x0054`, `0x0042` and `0x0051` are read into. How each field enters the position arithmetic (added to a vertical drop, to the running position along a row, or to the offset between stacked boxes) named the box size and the spacing values.
10. **Read the painters**: the box painter, the shadow painter, the border painter and the patterned-line routine, for how each shadow type, box shape, line style and in-box line is drawn.
11. **Follow individual fields.** For each value still unnamed, list every instruction that reads the field it is stored in, and read the code around it.
12. **Trace the interface code.** The menu and dialog resources name each command. Following the code that sets each document field, such as the Styles menu handler or the code that calls `GetScrollPos`, identified the GLOBALINFO fields, the border-style and thickness menus, and the line-style names.

### By running the program

The harness runs the 1995 `ORGCHART.EXE` in an x86 emulator, with every Windows call it makes answered in Python. A chart can be opened, painted, printed to a metafile, edited through the program's own menus, dialogs, mouse and clipboard, and saved. That gives four kinds of evidence:

| Kind | How | Tool |
|---|---|---|
| **Program-written samples** | Apply one feature through the interface and save. The stored form of every menu choice comes from the program itself. | `orgharness.generate` |
| **Taint tracing** | Follow every byte read from a file through the program's code. Shows which offsets it uses, keeps or writes back, and which it never touches. | `orgharness.run trace`, `fields` |
| **Effects** | Set a field to each value in turn and compare the program's verdict, drawing and saved file. Separates bytes that matter from bytes that are only copied. | `orgharness.run effects`, `sweep --effects` |
| **The harness's answers** | Mark every value the harness's Windows makes up (text measurement, the screen, the time, the printer, `WIN.INI`) and follow it into the saved file. Shows which saved fields depend on the machine, so which stubs must be faithful for a sample to be. | `orgharness.stubtrace` |
| **Measurement** | Build a chart of any shape record by record, have the program lay it out, and read its printed picture back as boxes, lines and text. | `orgharness.trees`, `orgharness.scene` |

A coverage-guided search (`orgharness.search`) also mutates charts and keeps those that reach code no sample runs. It led to several findings: the readers for arrowheads, the colour palette and the embedded size among them.

`emu.watch_writes` finds the code that sets a field, including writes made through stubs such as `SetRect`.

## What the evidence can and can't show

- **"The program ignores this" is strong but not absolute.** A byte that changes nothing when flipped could still matter in combination with other values, or for editing.
- **Everything measured is the 1995 build.** The later build and Org Plus have never been run.
- **Text measurement** uses the fonts on macOS, so it can differ from real GDI by a unit of rounding.
- **Pixels** have never been compared with Windows.

## Another version

If another build or edition turns up, [analysing another version](../format/versions.md#analysing-another-version) lists what to find out. The harness's emulator isn't tied to `ORGCHART.EXE`: `Emulator(path)` loads another 32-bit executable or DLL.
