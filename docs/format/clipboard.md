# The clipboard

Edit > Copy puts a complete OPX file on the clipboard, among other things.

## What is offered

Copy gives the clipboard an OLE data object (`OleSetClipboard`), so the data is made when a pasting application asks for it. Through the object's `GetData` it offers:

| Format | Medium | Contents |
|---|---|---|
| `ORGPLUS.4` (registered) | global memory | a `u32` length, then a **complete OPX file** of the copied boxes: signature, footer and checksums included |
| `CF_METAFILEPICT` | metafile | the chart as a picture: mapping mode 8 (`MM_ANISOTROPIC`), with its size in HIMETRIC (0.01 mm) |
| `Object Descriptor`, `Link Source Descriptor` | global memory | the standard OLE descriptors: class id, size, names |

## The OPX on the clipboard

It is written by the same code as a saved file.

**Copying the whole chart** gives the saved chart, with:

- the copied boxes and line segments marked selected ([`0x0088`](records/0x0088-selected.md));
- magnification 0 and no current box ([`0x0FFD`](records/0x0ffd-global-info.md) offset 20 = −1).

**Copying part of a chart** gives a chart of just that part:

- the first copied group becomes the root group: its parent group id is −1 and its parent box 0;
- [`0x0024`](records/0x0024-root-group.md) names it, and [`0x0052`](records/0x0052-start-group-style.md) holds its style;
- the canvas section has no connectors section and no drawing shapes section.

The copied root group can have several boxes, so the copy may have no single top box. The program opens it as a chart like any other.

## Marker formats

The program registers three formats of its own that carry no data. Each is a 2-byte block the program allocates and never writes:

| Format | Put on the clipboard by |
|---|---|
| `MSOB32` | copying boxes |
| `MSOL32` | Copy Setup, which copies a box's label setup |
| `MSOD32` | copying drawing objects |

The copied data itself stays inside the program, which pastes it from its own memory. With `CF_TEXT`, `CF_DIB` and `CF_BITMAP`, these are the formats the program looks for when it updates its menus, to enable Paste. It never looks for `CF_METAFILEPICT`, so a metafile alone can't be pasted.

Edit > Paste on the chart pastes a picture from `CF_DIB`, else `CF_BITMAP` (with `CF_PALETTE`). Only a paste over a picture in a box reads `CF_METAFILEPICT`, before the other two. See [pictures](pictures.md#where-pictures-come-from).

It also registers `Embed Source`, `Link Source`, `STDSCALE` and `Rich Text Format`. `Embed Source` saves the chart into a storage as an [embedded chart](embedding.md).

## Evidence

In the harness, `ui.clipboard_object_data(0xC004)` asks the program's data object for `ORGPLUS.4` as a pasting application would.
