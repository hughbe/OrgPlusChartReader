# Records

Every record the format is known to have. Each links to its page.

## How a record page is laid out

Each page has the same parts, leaving out any that would be empty:

1. a sentence saying what the record is, and a summary table: its length, the sections it appears in, and the C# class that reads it;
2. **Layout**: the fields, by payload offset;
3. sections on what the values mean;
4. **Reading**: what the program does with the record when it opens a file, where that differs from simply storing it;
5. **Versions**: what is known to differ between the 1995 build, the later build and Org Plus;
6. **Evidence**: where in the program, or in which samples, this was found.

"Samples" in the tables means the files in `Samples` that the later build saved, plus the one style file. `Samples/Generated` holds files the 1995 build wrote in the harness.

## Index

Lengths are payload lengths in bytes. "Program only" means the program can write the record but no sample from the later build has it.

### Header

| Id | Name | Length | Notes |
|---|---|---|---|
| [`0x0D0A`](0x0d0a-banner.md) | Banner | var | 1995 build only; ignored on read |
| [`0x0004`](0x0004-document-header.md) | DocumentHeader | ≥ 24 | OrgPlus 5 only, first; ignored on read |
| [`0x0001`](0x0001-password.md) | Password | 144 | |
| [`0x0003`](0x0002-0x0003-version.md) | VersionA | 8 | required |
| [`0x0002`](0x0002-0x0003-version.md) | VersionB | 10 | required; holds the writer id |

### Global info (`0x4005`)

| Id | Name | Length | Notes |
|---|---|---|---|
| [`0x0010`](0x0010-0x0012-field-definitions.md) | FieldCount | 2 | |
| [`0x0011`](0x0010-0x0012-field-definitions.md) | FieldIndex | 2 | also in box text |
| [`0x0012`](0x0010-0x0012-field-definitions.md) | FieldKind | 2 | field definitions only |
| [`0x0013`](0x0013-formula.md) | Formula | var | program only; ignored on read |
| [`0x0FFC`](0x0ffc-print-time-code.md) | PrintTimeCode | var | read only; also in box text |
| [`0x0FFD`](0x0ffd-global-info.md) | GlobalInfo | 34 | |

### Canvas (`0x4003`)

| Id | Name | Length | Notes |
|---|---|---|---|
| [`0x0021`](0x0021-view-units.md) | ViewUnits | 8 | required, first |
| [`0x0090`](0x0090-color-palette.md) | ColorPalette | var | program only |
| [`0x0020`](0x0020-page-info.md) | PageInfo | 34 | required |
| [`0x0091`](0x0091-embedded-size.md) | EmbeddedSize | 6 | program only |
| [`0x0098`](0x0098-recalculation.md) | Recalculation | 4 | |
| [`0x0022`](0x0022-page-setup.md) | PageSetup | ≥ 45 | |
| [`0x0089`](0x0089-dev-mode.md) | DevMode | var | |
| [`0x009B`](0x009b-fit-to-pages.md) | FitToPages | 10 | |
| [`0x0023`](0x0023-box-template.md) | BoxTemplate | var | in `0x400A`; the copy in `0x4003` is ignored on read |
| [`0x009C`](0x0025-0x009c-fonts.md) | FontInfo | 4 | in `0x400B` |
| [`0x0025`](0x0025-0x009c-fonts.md) | FontName | var | in `0x400B` |
| [`0x0026`](0x0026-title-part-index.md) | TitlePartIndex | 2 | in `0x4009` |
| [`0x0024`](0x0024-root-group.md) | RootGroup | 2 | |
| [`0x0052`](0x0052-start-group-style.md) | StartGroupStyle | 2 | ignored on read |
| [`0x0095`](0x0053-border.md) | ChartFrameBorder | 16 | same layout as `0x0053` |
| [`0x0096`](0x0092-shadow.md) | ChartFrameShadow | 16 | same layout as `0x0092` |
| [`0x1000`–`0x13E7`](0x1000-preserved.md) | Preserved record | var | written back unchanged by Org Plus; `0x1000` is the formulas' calculation order |
| [`0x2000`–`0x23E7`](0x1000-preserved.md) | Preserved record | var | OrgPlus 4's |
| [`0x00A2`](0x4016-backgrounds.md) | ChartBackgroundKey | 4 | OrgPlus 4 only |
| [`0x4016`](0x4016-backgrounds.md) | Backgrounds section | section | OrgPlus 4 only: `0x4020` sections of `0x00A4` and `0x00A3` |
| [`0x4022`](0x4022-reports.md) | Reports section | section | OrgPlus 5 only: `0x00A8` and `0x00A7` |

### Groups and boxes (`0x4006`, `0x4007`)

| Id | Name | Length | Notes |
|---|---|---|---|
| [`0x0041`](0x0041-group.md) | Group | 17 | |
| [`0x0042`](0x0042-group-layout.md) | GroupLayout | 18 | |
| [`0x0050`](0x0050-box-index.md) | BoxIndex | 2 | |
| [`0x0051`](0x0051-box.md) | Box | 36 | |
| [`0x0054`](0x0054-box-layout.md) | BoxLayout | 20 | also a canvas default |
| [`0x0087`](0x0087-picture-box.md) | PictureBox | 2 | program only |
| [`0x009A`](0x009a-exclude-from-calculations.md) | ExcludeFromCalculations | 4 | program only |
| [`0x00A1`](0x4016-backgrounds.md) | BackgroundKey | 4 | OrgPlus 4 only; also in `0x400E` |

### Styling, used in several places

| Id | Name | Length | Found in |
|---|---|---|---|
| [`0x0053`](0x0053-border.md) | Border | 16 | `0x4003`, `0x4007`, `0x400E` |
| [`0x0092`](0x0092-shadow.md) | Shadow | 16 | `0x4003`, `0x4007`, `0x400E` |
| [`0x0093`](0x0092-shadow.md) | LineShadow | 16 | `0x4003`, `0x4006`, `0x4012`, `0x400E` |
| [`0x0056`](0x0056-line.md) | Line | 14 | `0x4003`, `0x400C`, `0x4012`, `0x400E` |
| [`0x0094`](0x0094-arrow.md) | Arrow | 14 | `0x400C`, `0x4012`, `0x400E`; program only |
| [`0x0088`](0x0088-selected.md) | Selected | 2 | `0x4007`, `0x400C`, `0x4012`, `0x400E` |

### Text

| Id | Name | Length | Notes |
|---|---|---|---|
| [`0x0060`](0x0060-text.md) | Text | var | field labels, box text, title parts, text boxes |
| [`0x0061`](0x0061-text-style.md) | TextStyle | 8 | in `0x4010` |
| [`0x0070`](0x0070-numeric-value.md) | NumericValue | 8 | program only; ignored on read |
| [`0x0071`](0x0071-number-format.md) | NumberFormat | 18 | program only; ignored on read |
| [`0x009E`](0x009d-0x009e-link.md) | LinkLength | 4 | OrgPlus 4 only, in box text |
| [`0x009D`](0x009d-0x009e-link.md) | Link | var | OrgPlus 4 only, in box text |
| [`0x0099`](0x0099-field-flags.md) | FieldFlags | 4 | program only; ignored on read |

### Connectors and drawing shapes (`0x4012`, `0x400E`)

| Id | Name | Length | Notes |
|---|---|---|---|
| [`0x0055`](0x0055-connector.md) | Connector | 26 | |
| [`0x0083`](0x0083-shape.md) | Shape | 22 | |
| [`0x0084`](0x0084-fill.md) | Fill | 10 | |
| [`0x0097`](0x0097-anchor.md) | Anchor | 22 | program only |

### Pictures

How these combine is in [Pictures](../pictures.md). All are program only.

| Id | Name | Length | Found in |
|---|---|---|---|
| [`0x0080`](0x0080-picture-size.md) | PictureSize | 40 | `0x4008`, `0x400E` |
| [`0x0081`](0x0081-0x0082-bitmap.md) | BitmapHeader | var | `0x4008`, `0x400E` |
| [`0x0082`](0x0081-0x0082-bitmap.md) | BitmapData | var | `0x4008`, `0x400E` |
| [`0x0085`](0x0085-picture-data.md) | PictureData | var | `0x4008`, `0x400E` |

### OrgPlus 5's document (`0x4023`)

| Id | Name | Length | Notes |
|---|---|---|---|
| [`0x4023`](0x4023-embedded-document.md) | EmbeddedDocument section | section | in `0x4002`, after the canvas |
| [`0x00AA`](0x4023-embedded-document.md) | EmbeddedDocumentData | ≤ 65280 | the compressed document, in chunks |

### End of file

| Id | Name | Length | Notes |
|---|---|---|---|
| [`0x0D0B`](0x0d0b-writer-note.md) | WriterNote | var | OrgPlus 5 only: after the root section, before the footer |
| [`0x0FFF`](0x0fff-footer.md) | Footer | 10 | the last 14 bytes of the file |

## What each section reader handles

Each section's reader handles only the ids listed and skips the rest.

| Section | Ids handled |
|---|---|
| header (before `0x4002`) | `0x0001`, `0x0002`, `0x0003` |
| `0x4005` | `0x4008`, `0x0FFC`, `0x0FFD` |
| `0x4008` (field definitions) | `0x0011`, `0x0012`, `0x0060`, `0x0080` |
| `0x4003` | `0x0020`–`0x0022`, `0x0024`, `0x0053`, `0x0054`, `0x0056`, `0x0089`–`0x0093`, `0x0095`, `0x0096`, `0x0098`, `0x009B`, and sections `0x4006`, `0x4009`, `0x400A`, `0x400B`, `0x400E`, `0x4010`, `0x4012` |
| `0x4006` | `0x0041`, `0x0042`, `0x0050`, `0x0051`, `0x0053`, `0x0054`, `0x0056`, `0x0087`, `0x0088`, `0x0092`, `0x0093`, `0x009A`, `0x4008`, `0x400C` |
| `0x4008` (box text) | `0x0011`, `0x0060`, `0x0080`, `0x0081`, `0x0085`, `0x0FFC`, `0x4010` |
| `0x400C` | `0x0056`, `0x0088`, `0x0094` |
| `0x4012` | `0x0055`, `0x0056`, `0x0088`, `0x0093`, `0x0094` |
| `0x400E` | `0x0053`, `0x0056`, `0x0060`, `0x0080`–`0x0085`, `0x0088`, `0x0092`–`0x0094`, `0x0097`, `0x4010` |

So these are ignored wherever they appear: `0x0013`, `0x0070`, `0x0071`, `0x0099`, `0x0052`, `0x0D0A`, the canvas-level `0x0023`, `0x1000`–`0x13E7`, and the records and sections only OrgPlus 4 and 5 write: `0x0004`, `0x009D`, `0x009E`, `0x00A1`–`0x00A4`, `0x00A7`, `0x00A8`, `0x00AA`, `0x2000`–`0x23E7`, `0x4016`, `0x4020`, `0x4022`, `0x4023`. The 1995 build never reads `0x0D0B`, after the root section.

## Names in the C# reader

The C# classes mostly share these names. A few differ:

| Record | C# name |
|---|---|
| `0x0010` FieldCount | `BoxTextPartCount` |
| `0x0011` FieldIndex | `BoxTextPartIndex` |
| `0x0012` FieldKind | `BoxTextPartType` |
| `0x0020` PageInfo | `BodyInfo` |
| `0x0084` Fill | `ShapeColor` |
| `0x009C` FontInfo | `FontIndex` |
| `0x0D0A` Banner | `Copyright` |
| `0x1000` Calculation order | `CalculationOrderRecord` |
| `0x2000` Calculation order (OrgPlus 4) | `CalculationOrder32`, read as `CalculationOrderRecord` |
| `0x0012` kind 6 | `BoxTextPartType.Link` |
| `0x4001` Root section | `ParentSection` |
| `0x4002` Document section | `ContainerSection` |
| `0x4008` Text fields section | `BoxTextPartsSection` |
