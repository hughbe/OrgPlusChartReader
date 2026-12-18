# `0x0FFD` GlobalInfo

The state of the document's window: zoom, scroll position, the current box and the default layout styles. The program calls it GLOBALINFO.

| | |
|---|---|
| Length | 34 |
| Found in | `0x4005`, after the field definitions |
| Required | no, but if present it must come before the first `0x4003` |
| C# | `GlobalInfoRecord` |

## Layout

| Offset | Type | Field | |
|---|---|---|---|
| 0 | u16 | a constant | 4 or 8, by [build](#versions). Ignored on read. |
| 2 | u16 | **show branch markers** | 0 in every sample. |
| 4 | u16 | **show page breaks** | |
| 6 | u16 | ❓ a flag | 0 in every sample. Nothing reads it. |
| 8 | u16 | include the chart title in exported pictures | 1 |
| 10 | u16 | include drawing objects in exported pictures | 1 |
| 12 | i16 | **magnification** | [Below](#magnification). |
| 14 | u16 | **default group style** | A [layout style](../layout-styles.md). |
| 16 | u16 | a parameter stored with the default group style | 0 |
| 18 | u16 | **default assistant style** | A layout style. 25 in charts, 29 in the style file. |
| 20 | i16 | **current box: group id** | The group of the box the cursor is on; −1 when there is none. |
| 22 | i16 | current box: position in its group | Zero-based. (0, 0) is the first box of the root group. Ignored on read. |
| 24 | u16 | number of selected boxes | The count of boxes with a [`0x0088`](0x0088-selected.md). Ignored on read. |
| 26 | u8[4] | leftover data | Never written. "r Bl" in the style file. |
| 30 | u16 | **horizontal scroll position** | 0, 133 (style file), 219 (`TEMPLATE.MSO`). Where the program's window was scrolled, so it depends on the window's size. |
| 32 | u16 | **vertical scroll position** | 0 |

## Magnification

In tenths of a percent.

| Value | Meaning |
|---|---|
| 0 | Actual Size (100%) |
| +N | a fixed zoom of N/10 %: 500 is 50%, 2000 is 200% |
| −N | Size to Window, currently at N/10 % |

The −564 in the samples is Size to Window at 56.4%.

## The flags

**Branch markers (offset 2).** When shown, the box painter draws a 9 × 9 marker in the bottom-right corner of every box that has boxes below it, and a click on it is hit-tested apart from the box. Markers are also hidden when the magnification is below 50%, and when printing. Microsoft's edition forces them off.

**Page breaks (offset 4).** When hidden, the paint routine skips the page-break and guide lines. Picture export hides them so they don't appear in the exported image.

**Picture export (offsets 8 and 10).** When the chart is copied as a picture, offset 8 includes the title parts (other than the placeholder "Chart Title") in its bounds, and offset 10 includes drawing shapes (not connectors).

**Default styles (offsets 14 and 18).** Choosing an assistant style on the Styles menu stores it at offset 18 instead of offset 14.

## Reading

- Offset 0 is ignored.
- Offsets 8 and 10 are read, and then **both are set to 1** regardless. The two picture-export options are always on after a file is opened.
- Offset 20 is read into both of the fields that offsets 20 and 22 come from. Offset 22 is ignored.
- Offsets 24–29 are ignored, so the selection isn't restored from here.
- Offsets 12, 30 and 32 are read only when the chart isn't being imported into an existing window.
- Offsets 14 and 18 are converted from file style codes to internal ones.

### Without the record

A chart with no `0x0FFD` opens. The program uses its defaults: Actual Size, the root box as the current box, and, if no box is selected, it selects the root box and deselects any selected shape. It writes a GLOBALINFO of its own on save.

If the record comes after the first canvas section: "The GLOBALINFO section of this file does not occur before the first view."

## Versions

| | Org Plus for Windows 3.0, OrgPlus 4, the 1995 build, `TEMPLATE.MSO` | The later build | OrgPlus 5's preview |
|---|---|---|---|
| offset 0 | 4 | 8 | 34 |

Offset 0 is the record's version, raised by later programs. The 1995 build ignores it, so the difference has no effect there: no value from 0 to 16 changes the open, the drawing or the save.

When the program opens a chart from another edition it sets the default styles to 0 and 25.

🟡 Offset 6 is probably used by Org Plus. In the 1995 build no menu command or dialog changes it.

## Evidence

- `orgharness.stubtrace` finds the scroll positions (offsets 30–33) marked by `GetScrollPos` in `0x4B4972`, and, in a chart at Size to Window, the magnification (offset 12) marked by `GetClientRect` in `0x4BA684` and `LPtoDP` in `0x4E3D42`. Both depend on the size of the program's window.

- The writer is at `0x469770`.
- Offset 0 in other programs' files: 4 in all six of Org Plus for Windows 3.0's (`Samples/OrgPlus3`, `Samples/OPS`), 4 in all 46 of OrgPlus 4's charts and styles, 34 in all 68 of OrgPlus 5's charts and templates. `Ctor_OrgPlus3Samples_AreOrgPlusForWindowsFiles`, `test_orgplus4_writes_the_classic_format`, `test_orgplus5_keeps_its_document_beside_a_preview`.
- After an import the current box is the top box: offset 20 is the root group's id, which a [text import](../text.md#the-chart) need not number 1 (sample `Generated/TextImport/TopGroup`, root group 3).
- In memory: branch markers shown is document flag `0x02000000` **clear**; page breaks shown is `0x04000000` clear; offset 6 is document flag `0x00100000`.
- The only code that reads offset 6 is property `0x74` of the program's [property interface](../../reverse-engineering/program.md#the-property-interface), which nothing in this build asks for.
- The scroll positions come from `GetScrollPos` on the chart window. The program keeps the middle of the page in view: in the harness's 785 × 585 window, an imported chart is saved scrolled to (220, 300), and one at View > Double to (824, 1284) (samples `Generated/Org`, `Generated/TextImport`, `Generated/View/Double`).
- The default selection goes through the program's selection routines (`CHF_SetSelPos` and others).
- The harness's taint trace agrees: offsets 8–11 are kept and dropped on save, and offsets 0–1 and 22–29 are never read.
