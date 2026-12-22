# OPX documentation

An unofficial description of the `.opx` chart and `.ops` style files of Microsoft Organization Chart 2.0, and of how the program turns one into a picture.

Microsoft licensed the program and its format from Banner Blue Software's **Org Plus**, which is where the file signature `UOCF` and this project's name come from. Nothing here comes from official documentation: it was worked out from sample files and from the program itself.

## Where to start

| You want to | Read |
|---|---|
| Parse a file | [The format](format/README.md), then [the container](format/container.md) and [the structure](format/structure.md). Look records up in the [record index](format/records/README.md). |
| Cope with real files | [Advice for readers](format/reading.md) and [Versions](format/versions.md) |
| Draw a chart | [Rendering](rendering/README.md) |
| Write a file | [Writing a file](writing.md) |
| Edit a chart as the program does | [Editing](editing.md) |
| Use the C# library | [The C# library](library.md) |
| Find out more about the format | [Reverse engineering](reverse-engineering/README.md) |

## How the documentation is organised

```
docs/
  format/               what a file holds
    README.md           the format in one page
    conventions.md      types, strings, colours, units
    container.md        signature, records, sections, footer checksum
    structure.md        which records appear where, and the chart they describe
    records/            one page per record
    layout-styles.md    the layout style codes
    name-formats.md     how names are reformatted for display
    pictures.md         how the picture records fit together
    clipboard.md        the copy of a chart on the clipboard
    embedding.md        a chart embedded in another document
    property-stream.md  OrgPlus 5's own form of a chart
    reading.md          advice for readers
    versions.md         editions, builds and what differs between them
  rendering/            how the program lays a chart out and draws it
  editing.md            how the program's tools, menus and mouse change a chart
  writing.md            what a writer has to get right
  library.md            the C# reader and renderer
  reverse-engineering/  how all this was found, and what is still unknown
```

The format pages say what a file holds. The rendering pages say what the program does with it. Addresses in the program, traces and measurements are kept apart from both: each page ends with an **Evidence** section, and [reverse-engineering](reverse-engineering/README.md) holds the method and the program's internals.

## Conventions used throughout

### Which program

Three programs come up, and the documentation always says which it means:

| Name | What it is |
|---|---|
| **the program**, **the 1995 build** | `ORGCHART.EXE` of Microsoft Organization Chart 2.0, built 17 October 1995. It is the only program that has been disassembled and run, so every statement about behaviour is about it unless it says otherwise. |
| **the later build** | The unidentified, later build of Microsoft Organization Chart that saved the charts in `Samples`. Known only from its files. |
| **Org Plus** | Banner Blue's full product, which has features Microsoft's edition lacks. Known from the code Microsoft's edition still carries and from one style file. |

[Versions](format/versions.md) lists everything known to differ between them.

### How sure

A statement is **confirmed** unless it is marked. Confirmed means it was read from the program's code, or measured from what the program does, or it varies in controlled samples exactly as described.

| Mark | Meaning |
|---|---|
| (none) | confirmed |
| 🟡 | probable: fits the evidence, but not pinned down |
| ❓ | unknown: only what has been observed is given |

### Three kinds of field

The program doesn't treat everything it stores the same way, so the record pages use three terms:

- **ignored on read**: the program writes the value but takes no notice of it when it opens a file;
- **read only**: the program accepts the value from files made by Org Plus but never writes it;
- **program only**: the program can write the record, but no sample from the later build has it.

### Record names

Records are written as their id and a name, such as `0x0051` Box. The names are this project's. Where the program's own messages and exports give an original name, the [glossary](format/README.md#glossary) lists it.
