# `0x0091` EmbeddedSize

The size a host document gave the chart when it is embedded as an OLE object.

| | |
|---|---|
| Length | 6 |
| Found in | `0x4003`, between `0x0020` and `0x0022` |
| Status | program only |
| C# | `EmbeddedSizeRecord` |

## Layout

| Offset | Type | Field |
|---|---|---|
| 0 | u16 | cb = 6 |
| 2 | u16 | width, view units |
| 4 | u16 | height, view units |

## When it is written

Only when the chart is saved for embedding in another document. The program then saves to a temporary file. An ordinary save drops the record.

The host sets the size in HIMETRIC (0.01 mm). The program converts it to view units (× 144 ÷ 2540) and keeps it.

## Reading

The values are read into memory and never used: every value from 0 to 4000 gives the same open, drawing and printed picture. A reader can skip the record.

## Evidence

- The object's `IOleObject::SetExtent` is at `0x51EFD5`, and the embedding save, which sets the flag that makes the writer add the record, at `0x51C8B1`.
- Seen by setting that flag around the program's own save: `{6, 1234, 567}` came out between `0x0020` and `0x0022`.
