# `0x0089` DevMode

The printer's settings: a Windows `DEVMODE` structure for the printer named in [`0x0022`](0x0022-page-setup.md).

| | |
|---|---|
| Length | variable |
| Found in | `0x4003` |
| C# | `DevModeRecord` |

## Layout

A `DEVMODE` as Windows defines it: `dmDeviceName[32]`, `dmSpecVersion` (`0x030A` or `0x0400`), `dmDriverVersion`, `dmSize`, `dmDriverExtra`, `dmFields`, `dmOrientation`, `dmPaperSize`, `dmPaperLength`, `dmPaperWidth`, `dmScale`, `dmCopies`, `dmDefaultSource`, `dmPrintQuality` and so on, followed by the driver's private bytes.

## With no printer

The 1995 build always writes its printer settings when it saves, after [`0x0022`](0x0022-page-setup.md). On a computer with no printer installed, as in the harness, they are the program's own, whatever the chart held:

- a chart with a `0x0089` keeps the record's length and the bytes after `dmDuplex`. The device name is cleared, and the standard fields become a Letter page in landscape: `dmSpecVersion` `0x0400`, `dmDriverVersion` 0, `dmSize` `0x94`, `dmDriverExtra` 0, `dmFields` `0x713`, `dmOrientation` 2, `dmPaperSize` 1, `dmPaperLength` 2794, `dmPaperWidth` 2159, `dmScale` 100, `dmCopies` 1, `dmDefaultSource` 8, `dmPrintQuality` −4, `dmColor` 1 and `dmDuplex` 1. The page setup's printer name is emptied and its flag to use the default printer set;
- a chart with none gets a 148-byte record with those fields and zeros elsewhere.

The page setup's orientation and paper size are then taken from these fields.

## Reading

The program replaces its printer settings with the record. It opens the printer again if the device name, `dmDriverVersion` or `dmSize` differ from the current ones. It then sets [`0x0022`](0x0022-page-setup.md) offset 28 to 14 or 0 from what the printer reports.

The paper fields make no difference to the layout: the chart is laid out on the page the program's printer gives it ([the page](../../rendering/page.md)).

## Versions

| Writer | `0x0089` |
|---|---|
| the 1995 build | always written, as the whole of its printer-settings block |
| the later build | only when a printer has been set up: one sample has it |

## Evidence

- Every sample the harness opens and saves, with no printer installed, has these printer settings (`ProgramSaveTests`, which compares the C# save with the program's for every sample and 600 corpus charts).
