# Harness

Tools for working out unknown parts of the OPX format by experiment: change bytes in a chart, then run the original program's own code on the result to see what it does with them.

Underneath is the WindowsHarness library (`windowsharness`, in [../../WindowsHarness](../../WindowsHarness)): the x86 emulator and the Windows it runs on. This folder holds what is about Org Chart.

The parts:

- **`orgharness.mutate`** makes controlled changes to a file and always rewrites the footer checksums, so the program never rejects a mutant just for "Bad CRC".
- **`orgharness.app`** boots `ORGCHART.EXE` (the 1995 build, [versions](../docs/format/versions.md)) headless, opens a file in it and reports the verdict: accepted, or the message the program refuses it with. Any conversion messages the program shows are reported too.
- **`orgharness.run`** is the command line for opening files, sweeping a field's values and tracing what the program reads.
- **`orgharness.probes`** watches an open: `ReadTrace` records which bytes of the file the program's code reads, and which functions read them.
- **`orgharness.stubtrace`** makes a recipe's sample while marking what the harness's Windows answers (`GetTextExtentPointA`, `GetDeviceCaps`, `GetProfileStringA`, the font list and others in `SOURCES`), and reports the saved records and offsets each answer reached: `python -m orgharness.stubtrace Font/FaceArial --boot`.
- **`orgharness.effects`** changes bytes one at a time and reports what the program then does differently.
- **`windowsharness.emu`** is the x86-32 emulator underneath (Unicorn). Every Win32 import is a Python stub: `winapi` (kernel), `user32` (a small window system), `gdi32` (device contexts that log every drawing call) and `other` (common dialogs, registry, OLE). `CompareStringA`, `lstrcmpA` and `lstrcmpiA` compare as Windows NT does, from Microsoft's sorting weights for code page 1252 (`windowsharness.collation`). Dialogs are laid out in pixels from their dialog units and font, windows keep their scroll bars' range and position, and the mouse goes to the window that captured it or the one under it (`user32.drag`).
- **`windowsharness.disasm`** disassembles the program with imports and exports named, and finds callers and function starts.
- **`orgharness.ui`** drives the program through its menus, and **`windowsharness.dialogs`** runs its dialogs with scripted answers.
- **`orgharness.svg`** draws the program's drawing calls as SVG.
- **`orgharness.scene`** turns the program's printed picture (the metafile) into boxes, lines, text and bitmaps in page coordinates, for measuring layout. **`orgharness.dib`** decodes a bitmap the program draws as Windows does, for the goldens' digests.
- **`orgharness.trees`** builds charts of any shape record by record, from the program's own defaults, for layout experiments.
- **`orgharness.search`** mutates charts and keeps the ones that reach new code in the program.
- **`orgharness.generate`** makes sample charts by having the program apply each menu feature and save, and **`orgharness.diff`** compares two charts record by record.
- **`windowsharness.cfg`** builds a function's control-flow graph, with post-dominators and natural loops, for the trace's control-flow rules.
- **`windowsharness.ruleswiz`** runs a second program, Outlook 97's Rules Wizard (`RULESWIZ.DLL`), on `.rwz` rules files: its own loader and saver. **`windowsharness.mapi`** gives it the MAPI it needs, and **`windowsharness.seh`** dispatches Windows exceptions, so the C++ exceptions MFC throws reach the program's own `catch`. See [Outlook 97](#outlook-97).

## Setup

The emulator is [WindowsHarness](https://github.com/hughbe/WindowsHarness), which must be cloned next to this repository (`../../WindowsHarness` from here).

```bash
git clone https://github.com/hughbe/WindowsHarness ../../WindowsHarness
brew install cabextract
python3 -m venv .venv
.venv/bin/pip install --upgrade pip
.venv/bin/pip install -r requirements.txt   # installs WindowsHarness from ../../WindowsHarness, editable
.venv/bin/python -m pytest -n 6
```

The program is not committed as its own file. The first run extracts `ORGCHART.EXE` and `TEMPLATE.MSO` from `../Samples/msoc2.exe` into WindowsHarness's `.cache/`. This folder's own `.cache/` holds the chart corpora and the Org Plus 3.0 disc's files. Without WindowsHarness installed, `orgharness` finds it next to the repository, or wherever `WINDOWSHARNESS` points.

`tests/test_findings.py` reruns the experiments behind findings in the [docs](../docs/README.md): name formats, the unused fields, the shadow highlight, underline, arrowheads, the palette, the embedded size, pasted pictures, the picture sizing dialog, title parts, box sizes, and the [layout rules](../docs/rendering/README.md) (the page, packing, centring, shared sizes, shadows, gaps, stems, column styles and style 5). Run it after a change to the emulation to check the findings still hold.

## Mutating files

```bash
.venv/bin/python -m orgharness.mutate dump ../Samples/Layout/OneBox.opx
.venv/bin/python -m orgharness.mutate check out/*.opx
.venv/bin/python -m orgharness.mutate edit ../Samples/Layout/OneBox.opx -o out/a.opx set=0x0051:24:u16=5 dup=0x0053
.venv/bin/python -m orgharness.mutate sweep ../Samples/Layout/OneBox.opx -d out/sweep 0x0051:24:u16 0:40
```

A record is selected as `ID`, `ID#N` (the Nth occurrence in file order, from 0) or `ID#*` (every occurrence). Offsets are payload offsets, as in the [record pages](../docs/format/records/README.md). Operations: `set`, `flip`, `delete`, `dup`, `insert` (a new record after the selected one: `insert=0x0020:0x0091:0600d0021c02`), `append` (a new record at the end of the selected section: `append=0x400C#1:0x0094:0e00…`), `truncate`, `extend` and `poke` (raw file offset). See `python -m orgharness.mutate -h`.

Sections have no length field, so deleting, duplicating or resizing a record only shifts the bytes after it. Only the footer needs rewriting.

## Opening files in the program

```bash
.venv/bin/python -m orgharness.run open ../Samples/Lots.opx
.venv/bin/python -m orgharness.run edit ../Samples/Layout/OneBox.opx set=0x0003:2:u16=1002
.venv/bin/python -m orgharness.run sweep ../Samples/Layout/OneBox.opx 0x0003:2:u16 999:1003
```

```
     999..1001  accepted
    1002..1003  refused 0x5E4: MS Organization Chart cannot open files with this version of OPX.
```

From Python:

```python
from orgharness.app import OrgChart

chart = OrgChart()            # boots the program once, about 0.3 s
verdict = chart.open(data)    # about 0.15 s per file
verdict.accepted, verdict.code, verdict.message, verdict.shown

verdict = chart.open(data, paint=True, metafile=True, save=True)
verdict.drawing["paint"], verdict.drawing["metafile"], verdict.saved
```

The program picks its reader by the file's extension, so `chart.open(data, name="C:\\CHART.TXT")` imports delimited text instead (and `.ORG` and `.OPW` reach the old Org Plus readers). An import can ask questions: `dialogs` scripts the dialogs it runs and `answers` replies to its message boxes by a piece of their text, for example `answers={"name of its manager": 6}` (`IDYES`). An import doesn't go through the OPX loader, so `verdict.accepted` stays false; `chart.save()` writes what was imported.

How it works:

1. **Boot.** The program runs from its entry point. The C runtime starts, the program registers its window classes, builds the frame, the MDI client, the palette and the status bar, and creates its object store (a paged file in `C:\TEMP` on the virtual disk). It asks for a file (the stub cancels the dialog), and the run stops when it waits for input. That state is saved.
2. **Open.** Each `open` restores the saved state, puts the file at `C:\CHART.OPX` on the virtual disk and calls the exported `OEMOpenChart(path)`. That creates the document and chart windows and runs the OPX loader at `0x48B920`.
3. **Verdict.** The loader's return value is captured where it returns to its callers: 0 for accepted, otherwise the id of the string resource the program shows (`0x5DD`–`0x60E`). `shown` lists every message box, which includes the list of changes when a chart from another Org Plus edition is converted ([versions](../docs/format/versions.md#opening-a-chart-from-another-edition)).
4. **Phases.** An accepted chart can then go through three more phases, in order. Each phase's drawing calls are in `verdict.drawing`:
   - **paint:** `WM_PAINT` to the chart window, as on screen;
   - **metafile:** the chart drawn into a metafile by `0x4CF20C`, over the area `open(..., area=)` gives: the first page by default, or `app.WHOLE_CHART` (20 pages by 10) for the whole of a chart wider or taller than a page. The program leaves out what starts outside the area, and an area whose corner isn't at 0, 0 moves the picture. `drawing["metafile"]` holds only the calls made to the metafile. That is the picture an OLE host such as Word prints and pastes; this edition has no Print command of its own. The metafile is drawn differently from the screen: for example, with plain pens instead of geometric ones;
   - **save:** `OEMSaveChart` writes the chart to `C:\SAVED.OPX`, returned as `verdict.saved`. Saving a saved chart again gives the same bytes.

Things the stubs do on purpose:

- **Moveable memory works as on Windows.** `GlobalAlloc(GMEM_MOVEABLE)` returns a handle separate from the block, `GlobalReAlloc` keeps the handle, shrinks a block where it is and moves it only to grow it, and a size-0 reallocation discards the block. The program's object store depends on all of this, and its box delete (`0x4294D2`) keeps a pointer across a shrink ([`.ORG`](../docs/format/org.md#evidence)).
- **Window messages are delivered synchronously.** `SendMessage` and window creation run the window procedure as a nested emulated call.
- **Results are reproducible.** Memory is zeroed, and the time and tick count are fixed.
- **Fonts are real.** Text is measured with the metrics of the TrueType core fonts that ship with macOS: Arial, Times New Roman, Courier New and others (`windowsharness.fonts`). A face that isn't installed is replaced as Windows would, by Arial or Courier New. The fonts are listed to the program when it enumerates them. Measurements are in the logical units the program asks for, so they can differ from real GDI by a unit of rounding.
- **Drawing calls carry their transform.** Each entry in `emu.gdi_log` is `(name, hdc, args, transform)`. `gdi32.to_device(transform, x, y)` gives device coordinates.
- **Modal dialogs are answered with Cancel.** Common dialogs are cancelled too, and the registry is empty. What was asked for is in `emu.events`.
- **OLE gives just enough.** Registering a class succeeds. File and item monikers, the running object table and `IMalloc` are real objects: the program needs a moniker to open or save a file. Their methods do nothing, except `IMalloc`, which allocates from the emulated heap. Other OLE objects can't be created, and a failed create sets its out-pointer to NULL. Any unimplemented method that gets called is recorded in `emu.events`.

## Driving the program, and making samples

```python
from orgharness.ui import UI

chart.open(data)
ui = UI(chart)
ui.command(1101)                 # Edit > Select > All
ui.command(1603)                 # Boxes > Shadow > 3
saved = chart.save()
```

`UI.command` behaves like a menu click. The program gets `WM_INITMENU` and `WM_INITMENUPOPUP` first, so it can enable, grey and check items. A command it has greyed out raises `CommandDisabled`, as Windows would refuse it: for example, the Org Plus-only styles. The menus are loaded from the program's own resources, and `ui.commands()` lists every item with its state.

Dialogs run for real when they have a script. The dialog and its controls are built from the template, and the program's dialog procedure gets `WM_INITDIALOG`. The script then reads and sets controls and presses buttons:

```python
ui.answer("CHARTINFO", lambda dialog: print(dialog.text(102)))   # "Boxes in the chart"
ui.command(804)                                                   # Help > Chart Info...
```

A dialog with no script is cancelled without running.

```bash
.venv/bin/python -m orgharness.generate out/generated
.venv/bin/python -m orgharness.diff out/generated/Style/Style5.opx out/generated/Style/Style22.opx
```

`generate` runs each recipe and saves what the program writes, with a `manifest.json`. A recipe is a sample plus steps, each a menu command, a mouse action or a clipboard paste. A recipe can also edit the sample before the program opens it (`edits`, as mutate operations), for records no menu makes. 197 charts take about 50 s:

- **menus:** every layout style, shadow, border style and border line style; line thickness and line style; text alignment and zoom;
- **colours:** every swatch of the colour dialog, for text, box fill, border, line and background. The dialog's picker is the program's own control, clicked like a mouse would;
- **fonts:** faces, sizes and styles, through the common Font dialog (`ui.choose_font`);
- **structure:** the palette's box tools (subordinate, co-workers, manager, assistant), several boxes, and co-managers;
- **drawing:** straight and diagonal lines, and rectangles, dragged with the palette's drawing tools;
- **connectors:** every pair of anchor sides between two boxes, and two connectors between the same boxes. A same-side connector only runs outward: left to left towards a box further left, right to right towards a box further right. Two recipes draw them the other way and record the program's refusal;
- **pictures:** bitmaps of 1, 4, 8 and 24 bits pasted onto the chart, one large enough to need two chunks and one the program scales down;
- **edited:** arrowheads added to a drawn line and a connector, and a palette whose first swatch is then used, kept by the program's save.

The mouse actions are:
- `ui.tool(id)`: press a palette button (3001–3012);
- `ui.click(hwnd, x, y)` and `ui.drag(hwnd, start, end)`;
- `ui.connect(box, box, edge, edge)`: draw a connector;
- `ui.box_rects()` and `ui.box_centres()`: where the boxes are.

The clipboard is real: `ui.set_clipboard(format, data)` puts data on it for Edit > Paste (205), and what the program copies is kept in `emu.state["clipboard"]`. `ui.set_clipboard_bitmap(dib, depth, palette)` puts a device bitmap there as `CF_BITMAP` alone, with `CF_PALETTE` if asked, and the program reads its pixels back with `GetDIBits`; the clipboard makes no format from another. Edit > Copy hands the clipboard an OLE data object of the program's own; `ui.clipboard_object_data(format)` asks it for a format through its `GetData`, as a pasting application would. Format `0xC004` (`ORGPLUS.4`) is the copied chart as an OPX file ([the clipboard](../docs/format/clipboard.md)).

Mouse work happens at View > Actual Size, because zoomed out to fit the window the painter draws some boxes as outlines only. `ui.restore_view()` puts the view back, and recipes do this before saving.

For a connector, the program takes each end's anchor from where in the box the button is pressed or released: the left part gives left, the right part right, the middle top or bottom. The drag needs the chart window's own DC. Its class has `CS_OWNDC`, so the program converts mouse positions with the mapping its painter left in that DC, and the harness keeps one DC per such window, as Windows does.

`diff` matches records by section, id and occurrence, so a change shows as a record, its offsets and its old and new bytes:

```
~ 0x0053#0 4002/4003/4006/4007: [2] 01->0d          Boxes > Border Style > 3
~ 0x0FFD#0 4002/4005: [12-13] 96fe->f401             View > 50% of Actual
~ 0x0056#0 4002/4003: [4] 02->06                     Lines > Thickness > 3 pt
```

## Drawing the program's picture

```bash
.venv/bin/python -m orgharness.svg ../Samples/Connectors/Co6.opx co6.svg --metafile
```

`svg` replays a phase's drawing calls as an SVG: the program's own picture of the chart, a reference to compare a renderer of our own against. `--metafile` draws the metafile, which is the picture an OLE host prints. It is drawn over the whole chart (`app.WHOLE_CHART`), every page of it, in the program's logical units. Without `--metafile`, the screen paint is drawn in the chart window's pixels. That is zoomed to fit the window, and some boxes are only redrawn from the program's cached image, so the metafile is the complete picture.

Pens (colour, width, dash style), brushes, rectangles, polygons, lines and text (face, size, weight, alignment) are drawn as GDI would draw them. Bitmaps the program stretches onto the page (pictures) are embedded as images. Other bitmap copies and selection feedback aren't drawn.

## Measuring layout

```python
from orgharness import trees
from orgharness.scene import Scene

data = trees.build([[[], []], []], texts={2: ["Name", "Title"]})   # a root, two children, two grandchildren
scene = Scene.of(chart.open(data, metafile=True))
scene.boxes                                                        # outlines: (left, top, right, bottom)
```

`trees.build` writes the groups and boxes of any tree, with text on chosen boxes and a layout style for every group, so a layout rule can be tested on exactly the shape that shows it. A child written `"M"` is a co-manager, the other children in its list hanging below the co-managers; a child written `"A"` (or `("A", children)`) is an assistant, written as the program writes one: in a style 25 group with a silent position, under which the parent's other children go. `Scene` reads the shapes back in page view units. The [rendering pages](../docs/rendering/README.md) have the rules found this way.

`goldens` records everything the program prints for every sample, over the whole chart (boxes, lines, polygons, text, and the frames and bitmaps of pictures, in page view units, with their pens, brushes and fonts, one primitive per line; a bitmap is kept as its size and a digest of its pixels, decoded by `orgharness.dib` as Windows decodes them), into the C# tests' `Data/layouts.json`. `--trees N` first adds N random trees to `Samples/Generated/Trees`, `--styled N` N trees with a random layout style per group to `Samples/Generated/StyledTrees`, and `--jobs N` shares the samples among N copies of the program. `--missing` records only the samples the file doesn't have yet, and `--only PATH...` only those named (relative to `Samples`), keeping the rest of the file:

```bash
.venv/bin/python -m orgharness.goldens ../Explorer/OrgPlusChartReader.Tests/Data/layouts.json --jobs 8
.venv/bin/python -m orgharness.goldens ../Explorer/OrgPlusChartReader.Tests/Data/layouts.json --missing
```

`saves` opens and saves every sample in the program and records the SHA-256 of each saved file, or null for a chart the program refuses, into the C# tests' `Data/saves.json.gz`, which `ProgramSaveTests` compare `ProgramSave.Apply` against. `--corpus LIST` adds the corpus charts listed (paths relative to `.cache/corpus`):

```bash
.venv/bin/python -m orgharness.saves ../Explorer/OrgPlusChartReader.Tests/Data/saves.json.gz --corpus ../Explorer/OrgPlusChartReader.Tests/Data/saves-corpus.txt --jobs 6
```

## The layout code

`orgharness.layout` works on the program's layout routines themselves: the 69 routines reached from the group layout, the row routine and the column routine, about 16,000 instructions.

```bash
.venv/bin/python -m orgharness.layout functions                       # the routines and their sizes
.venv/bin/python -m orgharness.layout coverage cov.json CHART.opx...  # which blocks of them each chart runs
.venv/bin/python -m orgharness.layout report cov.json                 # blocks run, and branch sides never taken
.venv/bin/python -m orgharness.layout state CHART.opx                 # each group as the row and column routines leave it
.venv/bin/python -m orgharness.layout decompile out/decomp            # C for each routine (needs `brew install ghidra`)
.venv/bin/python -m orgharness.layout decompile out/sizing --roots 0x43F494  # C for what other routines reach (named ones such as TENProc too)
```

`python -m orgharness.contours OUT.json CHART.opx... --random N` records calls of the program's [contour](../docs/rendering/contours.md) routines, both made while it lays charts out and made directly on random contours, for the C# tests' `Data/contours.json`:

```bash
.venv/bin/python -m orgharness.contours ../Explorer/OrgPlusChartReader.Tests/Data/contours.json ../Samples/Generated/**/*.opx --per-chart 40 --random 1500
```

`python -m orgharness.rows OUT.json.gz CHART.opx... --more @LIST` records calls of the program's row routine (`0x421E72`, [groups](../docs/rendering/groups.md#the-row-routine)): every group block each call reads or writes, before and after, and each group below as it was handed to be laid out and as it came back. Every call the charts make is kept, and from the charts in `--more` (or listed in a file, `@LIST`) only calls that take a branch of the routine no kept call took. The C# tests' `Data/rows.json.gz` is made so, from the generated samples and the probe and corpus charts. Each group below's layout also keeps what it returned and the bytes it changed in the other blocks (a column's layout can change its parent's entry).

`python -m orgharness.columns` records the column routine (`0x41D011`, [groups](../docs/rendering/groups.md#the-column-routine)) the same way, into the tests' `Data/columns.json.gz`. The calls a test takes from the recording are the routine's calls of the group layout for each row of boxes (`0x41DA63`, `0x41DB07`) and its call through the style table for a chain's next group (`0x421780`): each keeps the block handed over, what came back, the call's group and any group first seen in it as they were after, and the bytes it changed in the others.

`python -m orgharness.sizing` records the sizing driver (`0x43F494`, [box size](../docs/rendering/box-size.md#how-the-program-sizes-boxes)) the same way, into `Data/sizing.json.gz`: each call's groups and table of levels (document object 100, `0x68`) before and after, and each box it measured (`0x440DAD`, called at `0x440374`) with the block handed over, the block and table it left and its result. `python -m orgharness.measures` records the box measure itself, into `Data/measures.json.gz`: the block, table, compiled template, the box's texts and the document's fields it was handed, each text object it stored (`0x4D9D6A`, by where in the measure: made from the blank text, measured, put through a name format or wrapped) with the text control's width at the time, each label's width (`0x44092D`), the text control's state and the document's fonts, and all of them as it left them. The text control keeps its width from one measure to the next, so the recorder follows message `0x472` from the driver's first. `python -m orgharness.passes` records each call of the top of the layout (`0x4375BE`), into `Data/passes.json.gz`: the groups and table of levels before and after, and each box measured with what it left; given more charts with `--more @FILE`, it keeps only calls that take a branch none before took. `python -m orgharness.opened` records every group block, the table of levels, each box's texts, the fields, the title, the face map and the sizing driver's blank text as the open first sizes the boxes, and the groups and levels again after the open's sizing and after its layout, and then the paint walk's calls of its line and box painters as it draws the whole chart into a metafile and four areas that cut through it, into `Data/opened.json.gz`; `python -m orgharness.opened fuzz DIR` writes charts of random font tables, texts, run properties and picture fields to record, and `--embed` keeps each recorded chart's bytes, for charts outside the repository; where the store keeps a copy of a block it is changing, it takes the block the store last gave for the group's id. `python -m orgharness.painted OUT.json.gz CHART|@FILE … --variants N` prints each chart after changing its groups' drawing at random as the print's first walk starts (the line's width, colour and shadow, segments' flags for arrowheads, patterns and lines drawn both ways, and each box's border widths, line style and colours, fill, shape and ratio and shadow), and keeps the changed group blocks with the picture, for `PaintedTests` (`Data/painted.json.gz`); each variant has its own seed, and `--embed` keeps each chart in its case, for charts outside the repository. `python -m orgharness.templates` records each box template the program compiles as it opens a chart (`0x49424E`, [box templates](../docs/format/records/0x0023-box-template.md#compiling)), into `Data/templates.json.gz`: the record and the bytes the read buffer holds after it, each field's type, and the compiled block and its copy without picture fields; `python -m orgharness.templates fuzz DIR` writes charts of random templates to record.

`python -m orgharness.textcontrol` records the program's [text control](../docs/rendering/text-control.md) (`TENProc`, `0x4F230D`), into `Data/textcontrol.json.gz`: each sequence of messages sent to it, from the first after an object is read back to the next whole object read back (message `0x471` with `0x400`), with the control's state block, the text, runs and lines it held, the document's font list and face map, each message and the object read back. A sequence the name formatter (`0x444E40`) sends starts at the formatter, before it capitalises the last name, and keeps the format. `--names` also opens a chart for each name format of a box for each of `NAMES`, some with runs of their own, and keeps the formatter's sequences.

Coverage says which branches our charts exercise, so a chart can be built for each side no chart takes yet. `state` (the `LayoutState` probe) keeps each group's block as the routine laying it out returns: a port of the routines must leave the same values. `decompile` runs Ghidra's headless analyser with `ghidra/Decomp.java`.

## Searching for new code

```bash
.venv/bin/python -m orgharness.search out/search --seconds 300 --corpus out/generated
```

`search` mutates charts and keeps those that make the program run code no earlier run did. Coverage is the set of the program's basic blocks that ran during the open, paint, metafile and save. It starts from the samples (and `--corpus` directories) and keeps each new mutant in `OUTDIR` with `found.json`, which gives its parent, the mutation, the verdict and the functions it reached first.

The mutations work on the record tree, so every mutant is well formed and has the right footer:
- flip a bit, or set a field to a boundary value;
- delete, duplicate, truncate or extend a record;
- splice in a record from another chart;
- change a record's id;
- insert a record the reader handles but no sample has (pictures, arrows, anchors, the colour palette, field extras) into a section that accepts it.

In five minutes it runs about 600 mutants and lifts coverage from 476 functions to about 500. The new code includes the readers for arrowheads (`0x0094`), the colour palette (`0x0090`) and the embedded size (`0x0091`). The kept mutants are inputs for `trace` and `effects`.

## Which bytes does the program read?

```bash
.venv/bin/python -m orgharness.run trace ../Samples/Layout/OneBox.opx
.venv/bin/python -m orgharness.run fields $(find ../Samples -iname "*.opx" -o -iname "*.ops")
```

`trace` opens a file, then paints it, draws the metafile and saves it. For every record it lists:
- the payload offsets the program used, and the functions that used them (addresses to look up with `windowsharness.disasm`);
- the offsets used while painting, and while drawing the metafile;
- the offsets written back to the saved file;
- the offsets it only kept;
- the Win32 calls that received a value derived from them.

`fields` combines many files by record id and section, so an offset that no file used, kept or saved is one the program ignores. It runs one process per CPU, and takes about 2 minutes for all the samples on 10 cores.

```
id     section                  count  lengths  used                    painted              printed              saved                kept    never read
0x0051 4002/4003/4006/4007        134  36       2-3, 6-15, 18-23, 28-33 2-3, 6-7, 10-15, …   2-3, 6-7, 10-15, …   2-3, 6-7, 10-11, 20-33 -     0-1, 4-5, 16-17, 34-35
0x0FFD 4002/4005                  109  34       2-7, 12-15, 18-21, 30-33 2-7, 12-13          2-7, 12-13           2-7, 12-13, 16-17, 20-21 8-11 0-1, 22-29
```

```
00049D 0x0092 4002/4003/4006/4007  len 16  used 2-10  by 425F90, … 49607A, …  painted 2-10  printed 2-10  saved 2-10, 12-14  calls CreatePen, ExtCreatePen, LineTo, MoveToEx, Polygon, …
```

How it works: this is taint tracking. Every `_lread` from the chart marks the bytes it fills with the file offsets they came from. A hook on every instruction, and on every memory access, passes the marks on:

- **Moves** (`mov`, `movzx`, `push`, `pop`, `movs`, `stos`, `lods`, `xchg`) carry the marks byte for byte.
- **Everything else** gives what it writes the union of its inputs' marks. That covers arithmetic, shifts, logic, `lea` and the flags. So a unit conversion, or a colour rebuilt from three bytes, stays connected to the file bytes.
- **Constants and `xor r, r`** clear what they write.
- **Branches mark what they control.** After a conditional branch on marked flags, writes in that function's frame take the condition's marks until the two paths meet again. The meeting point is the branch block's immediate post-dominator in the function's control-flow graph (`windowsharness.cfg`), or the function's return when they only meet there. So a box type that a `switch` turns into the box's state stays connected to its byte. To keep the marks meaningful:
  - loop exits (a branch in a natural loop with a target outside it) mark nothing, or the whole loop body would depend on the loop's bound;
  - branches decided by bytes of more than 3 records mark nothing, such as a search or a reading loop;
  - record headers (ids and lengths) are structure and never become implicit marks.
- **Table lookups carry the index.** A load from a table in the program (`[table + ecx*4]`, or `[ecx + table]`) gets the index register's marks as well as the entry's. So a style code that picks a layout routine from a table stays connected to the routine it picked. Plain pointer dereferences don't pass the pointer's marks on.
- **Flag words are tracked bit by bit.** The program's two flag helpers (`0x4E43FC`, `0x4E443E`) turn a value into a bit with a branch. The trace records which bit each value set. An `or`, `and` or `xor` of a constant into the word changes only the bits it touches. A `test` or `and` with a constant mask takes only the marks of the bits it selects.
- **Stubs:** copies the Python stubs make (`lstrcpyA`, `GlobalReAlloc` moving a block, `CopyRect`) keep their marks, and so do bytes paged out to the program's temporary files. The trace also records where each file byte lands in the saved file.

An offset is **used** when a value derived from it decides something during the open, the paint or the metafile:
- a branch, `setcc`, `cmovcc` or `adc` consumes flags computed from it (`cmp [x], 3; jne …` uses x);
- it forms part of a memory address (an index, or a pointer);
- it is passed to a Win32 call, or a stub reads it (`lstrcmpA`, `TextOutA`).

The save phase's tests don't count: the saver testing a flag in order to write it back isn't a use of it. An offset is **saved** when it reaches the saved file, and **kept** when it was only moved or converted, and neither used nor saved.

[Open questions](../docs/reverse-engineering/open-questions.md#values-the-program-stores-but-never-uses) lists values the program stores but never uses, and the trace agrees. `0x0051` offset 24, `0x0020` offset 20, `0x0042` offset 2 and the `0x0FFD` offset 6 flag are all saved but not used. `0x0FFD` offsets 8–11 are kept and dropped on save.

Checked against `effects` on every byte of `ShadowBottom.opx`, for the group, box, border, shadow, line and global records (552 runs):
- every byte that changes the screen or the metafile is traced as used;
- every byte that changes the saved file is traced to it, or as used.

Limits:

- **Some control flow isn't followed.** Loop exits, branches over many records, and branches in one function that decide what a callee does don't mark what they control. `effects` still shows the outcome.
- **Pointers don't pass marks on.** `mov eax, [ebx]` with a marked ebx is a use of ebx, and gives eax only the marks of the bytes it loads (table lookups are the exception).
- **A direct write other than a constant `or`, `and` or `xor`** gives a flag word marks for the whole word again.
- **Speed:** a traced run through all the phases takes about 5–10 s, against 0.2 s without the trace.

## What does each byte do?

```bash
.venv/bin/python -m orgharness.run effects ../Samples/Layout/OneBox.opx --id 0x0FFD --details
```

```
0x0FFD 4002/4005
    drawn    4-5, 12-13, 30-33
    saved    2-3, 6-7, 14, 16-21
    same     0-1, 8-11, 15, 22-29
         4 drawn: call 1: Text became Line
         6 saved: saved bytes differ at 0x298
```

To see what every value of one field does, sweep it with `--effects`. Each value goes through every phase and is compared with the unchanged file, and runs of values that behave alike are grouped:

```bash
.venv/bin/python -m orgharness.run sweep ../Samples/Layout/OneBox.opx "0x0053#1:2:u16" 0:60 --effects
```

```
             0  drawn  (e.g. call 2 Polygon: …)
          1..2  same
          3..5  drawn  (e.g. call 7 Line: (157, 1) -> (7, 1))
          6..9  same
            10  drawn  …
```

That is the border-style table of [`0x0053`](../docs/format/records/0x0053-border.md), read off the program: the values it knows draw differently, and any other value is the default, so it changes nothing, not even the saved file. Fields of any width work (`u8`, `u16`, `u32`, `i16`, `i32`).

`effects` changes each payload byte of the chosen records, then opens, paints, draws the metafile and saves each mutant, and compares the result with the unchanged file. By default it XORs each byte with 0x01 and with 0x80; `--flip` picks other masks, and the footer is fixed each time. Each byte is reported as the first of these that applies:

| Outcome | Meaning |
|---|---|
| `refused` | the program refused the file |
| `failed` | the program crashed or looped |
| `shown` | a different message, such as a conversion |
| `drawn` | the screen drawing changed (with the first drawing call that changed) |
| `printed` | the metafile changed |
| `saved` | the saved file changed |
| `same` | nothing changed: the program ignores the byte, or drops or recomputes it when it saves |

Each run takes about 0.35 s.

"same" is strong evidence that the program ignores a byte. A byte could still matter in combination with other values, or for editing, and a flip tries only one other value.

## Lower level

The emulator is WindowsHarness's: its README says more.

```python
from windowsharness.emu import Emulator
from orgharness import routines

emu = Emulator()
total, rotxor = routines.checksum(emu, data)  # the program's routine at 0x4C0880
```

- `emu.call(address, *args, budget=…)` calls a cdecl or stdcall function and returns EAX. A run fails with `EmuError` when it hits an import with no stub, makes a bad memory access, runs past its budget (blocks of code, `windowsharness.budget`), or (at the message loop) has nothing left to do. The error's `kind` says which.
- `emu.snapshot()` and `emu.restore()` save and roll back memory, registers and the stubs' state.
- `checkpoint.Checkpoint(emu, server, …)` saves a whole running setup: every emulator it reaches (memory, registers, hooks, file-mapping views) and the contents of every Python object reachable from it, including closures and the Exchange server. `restore()` puts those contents back into the same objects, as often as needed, so a started Outlook comes back in about 0.01 s. `unchanged()` says whether anything differs.
- `checkpoint.reuse(key, make)` makes a setup once per process and puts it back as made for each later caller. `outlook97.start()` on such an emulator, with nothing changed but the steps `drive()` queued, starts from a checkpoint at Outlook's first idle in its main message loop, made the first time; `outlook97.resume()` carries on a run that stopped idle there. `HARNESS_NO_REUSE=1` turns reuse off, for comparison.
- `emu.watch(address, fn)` runs `fn(emu)` whenever execution reaches an address.
- `emu.watch_writes(begin, end, fn)` calls `fn(pc, address, data, stub)` for every write to a range, both the program's own stores and the writes stubs such as `SetRect` make for it (with the stub's name and caller), which Unicorn's own hooks miss; it returns a function that stops watching. It finds which code sets a field: the stack frame's rectangle ([stacks](../docs/rendering/lists-and-stacks.md#stack-style-6)) was traced to `0x436D89` this way.
- `emu.files` is the virtual disk, keyed by upper-case path.
- `emu.messages` holds the text of every message box. `emu.api_log` lists every Win32 call with its arguments. `emu.gdi_log` lists every drawing call.
- `emu.strings` holds the string resources.

The executable is mapped at its preferred base (`0x400000`), so the addresses in the [docs](../docs/reverse-engineering/program.md) can be used as they are.

```bash
.venv/bin/python -m windowsharness.disasm 0x48B920 -n 100 --no-stop
.venv/bin/python -m windowsharness.disasm --callers 0x48B920
```

## Other programs' files

`orgharness.orgplus3` reads Org Plus for Windows 3.0's disc (set `ORGPLUS3_ISO`). `orgharness.orgplus45` unpacks HumanConcepts' OrgPlus 4.0 and OrgPlus 5 installers into `.cache/orgplus4` and `.cache/orgplus5`, checking each by SHA-256 (set `ORGPLUS4_INSTALLER` and `ORGPLUS5_INSTALLER`; both need `cabextract`). OrgPlus 4's InstallShield 5 cabinet is read by the module itself.

```bash
.venv/bin/python -m orgharness.orgplus45 5 /tmp/orgplus5     # copy every file of OrgPlus 5
```

```python
from orgharness import orgplus45
charts = orgplus45.charts(4)                     # name -> bytes, every .opx, .ops and .opxt
background = orgplus45.background(data)          # a 0x4020 section's joined 0x00A3 data
signature, header, stream = orgplus45.document(chunks)   # OrgPlus 5's 0x00AA data, decompressed
```

The installers' files are HumanConcepts': they stay in the cache and aren't committed. The tests that use them skip when the installers aren't there.

## Outlook 97

The harness also runs Outlook 97's Rules Wizard, Exchange's assistants and Windows Messaging's MAPI, for OutlookRulesReader and PstReader. That is all in WindowsHarness now: see its README.

## Org Plus for Windows 3.0

`windowsharness.win16` runs a 16-bit Windows program, an NE executable, as `emu` runs a 32-bit one. The program it runs is Banner Blue's `OPW.EXE` from the Org Plus for Windows 3.0 disc (`orgharness.orgplus3`, set `ORGPLUS3_ISO`). `orgharness.opw` boots it once and opens and saves charts in it:

```python
from orgharness.opw import OrgPlus, DEFINE_LABELS

opw = OrgPlus()                            # boots OPW.EXE and its DLLs to its message loop, about 0.5 s
verdict = opw.open(data, save=True)        # OPW's own reader and writer; about 1 s for a disc sample
verdict.accepted, verdict.code, verdict.shown, verdict.saved
opw.command(DEFINE_LABELS, {"DEFINEFIELDS": define, "AMOUNTSOPTIONS": options})   # a menu command, its dialogs scripted
opw.import_picture(bmp)                    # File > Import Picture..., through IMAGEMAN and IMGBMP.DIL
```

How it works:

1. **The machine.** Unicorn runs the program's code in 16-bit protected mode at ring 3, with an LDT as Windows 3.1 enhanced mode sets one up. Each of the program's segments is a global memory block with its own selector, and its relocations are applied. Each `GlobalAlloc` gets a selector too: a moveable block's handle is its selector less one, `GlobalLock` returns selector:0, and a block over 64 KB gets a run of selectors 8 apart (`__AHINCR`). DGROUP holds the static data, the stack and the local heap, with the instance header InitTask fills. Floating point is the program's own x87 code.
2. **Modules.** The program and every DLL on the disk are NE modules, loaded as Windows loads them (`load_module`): each segment a block with its own selector, a DGROUP of its own for a library, relocations applied, and the exported routines' `mov ax, ds; nop` prologues patched to `mov ax, DGROUP`. A module the program imports is loaded first when its file is there, and libraries start (their entry point, with DS, DI and CX set as Windows sets them) on the task's stack before the program does. `LoadLibrary`, `GetProcAddress` and `FreeLibrary` work on them, and the last `FreeLibrary` unloads a library through its WEP, so the next load starts it afresh. `OrgPlus` installs the disc's DLLs where its installer puts them: `CTL3DV2.DLL` in `C:\WINDOWS\SYSTEM`, `IMAGEMAN.DLL` and its BMP driver `IMGBMP.DIL` beside `OPW.EXE`. They run as they are: CTL3D's CBT hook subclasses every dialog and its controls, and IMAGEMAN finds its drivers with `int 21h` find-first and reads pictures with them. `BBDISP.DLL`, which only the installer uses, loads with `w.load_library(b"BBDISP.DLL")`.
3. **Windows's own modules.** Each import of KERNEL, USER, GDI and the rest is a thunk, `int 0xF0; retf N`. The interrupt hook only notes the interrupt and stops Unicorn. The run loop then calls the import's Python handler (registered with `api16`), which reads the Pascal arguments off the stack and returns AX or DX:AX, and the program goes on with the `retf`. `int 21h` takes the same path to the DOS calls. A handler that calls back into the program (a window procedure, a dialog procedure, an enumeration callback) does so outside Unicorn, so Unicorn is never re-entered: re-entering it from its interrupt hook crashes it. An import without a handler stops the run with its name.
4. **The message loop.** When `GetMessage` finds the queue empty, the loop is parked and the run returns. A later `call` runs below the parked frame, and `resume` lets the loop take the next message.
5. **Snapshots.** `snapshot()` and `restore()` save and restore memory, registers and the handlers' state, so every `open` starts from the booted program.

What the handlers do, by module:

- **`kernel16`**: memory (global blocks as selectors, a local heap in each module's DGROUP), files on the virtual disk (`w.files`, `OpenFile`, `_lread`…, and the DOS calls through `int 21h` and `DOS3Call`, find-first and the current directory among them), atoms, modules and their resources, and profiles. Profiles are INI text in `w.files`. The default `C:\WINDOWS\WIN.INI` has the `[intl]` section Windows 3.1 Setup writes for the United States, which OPW's amount fields format with.
- **`user16`**: window classes and windows, window properties, hooks (the CBT hook's window creation is called), messages, MDI, the standard controls (subclassable through their class procedures, as CTL3D does), menus from the program's resources, message boxes (answered with their default button unless `w.state["message_box_answer"]` says otherwise) and modal dialogs, built from their templates and driven by scripts in `w.state["dialog_scripts"]` with the same calls as `dialogs.Dialog` (`select_text`, `check`, `click`, `ok`…). An unscripted dialog is cancelled.
- **`gdi16`**: GDI with `gdi32`'s model of DCs, objects and mapping, Win16's calling conventions and structures, text measured with the same TrueType fonts. Drawing calls go to `w.gdi_log`.
- **`opw16`**: the program's other DLLs. `WIN87EM` (its floating-point calls are logged; the x87 code itself runs), `KEYBOARD`, `SHELL` (a registry in Python), `OLESVR` (registration only: OPW is never an OLE server here), `COMMDLG` (file dialogs answered from `w.state["file_dialog"]`; ChooseFont and PrintDlg cancelled), and the two DLLs OPW expects that aren't on its disc: `OPWFEN`, Banner Blue's object-store file table, implemented from how OPW uses it, and `IMGX`.

`python -m orgharness.win16check` checks every handler's declared arguments against the bytes pushed at each call site, in OPW and in the four DLLs. A wrong size leaves the stack unbalanced after the `retf`, so the check runs in the tests.

## Next steps

1. Control flow into callees, and floating point, in the trace.
2. CI for the harness tests.
3. A writer in C#, checked by having the program open what it writes and save it back unchanged.
