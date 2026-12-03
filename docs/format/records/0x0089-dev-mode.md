# `0x0089` DevMode

The printer's settings: a Windows `DEVMODE` structure for the printer named in [`0x0022`](0x0022-page-setup.md).

| | |
|---|---|
| Length | variable |
| Found in | `0x4003` |
| C# | `DevModeRecord` |

## Layout

A `DEVMODE` as Windows defines it: `dmDeviceName[32]`, `dmSpecVersion` (`0x030A` or `0x0400`), `dmDriverVersion`, `dmSize`, `dmDriverExtra`, `dmFields`, `dmOrientation`, `dmPaperSize`, `dmPaperLength`, `dmPaperWidth`, `dmScale`, `dmCopies`, `dmDefaultSource`, `dmPrintQuality` and so on, followed by the driver's private bytes.

## Reading

The program replaces its printer settings with the record. It opens the printer again if the device name, `dmDriverVersion` or `dmSize` differ from the current ones. It then sets [`0x0022`](0x0022-page-setup.md) offset 28 to 14 or 0 from what the printer reports.

The paper fields make no difference to the layout: the chart is laid out on the page the program's printer gives it ([the page](../../rendering/page.md)).

## Versions

| Writer | `0x0089` |
|---|---|
| the 1995 build | always written, as the whole of its printer-settings block |
| the later build | only when a printer has been set up: one sample has it |
