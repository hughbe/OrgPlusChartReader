# `0x0087` PictureBox

Marks a box that shows a picture instead of its text template. An Org Plus feature.

| | |
|---|---|
| Length | 2 |
| Found in | `0x4007`, after the box's `0x0051` |
| Status | program only |
| C# | `PictureBoxRecord` |

## Layout

Two bytes of leftover data. Only the record's presence matters.

## What it does

A box's template is a program object identified by a class and an id. Normally it is a label setup, a [`0x0023`](0x0023-box-template.md). When the reader sees this record it switches the box's template to the picture class.

This is a different thing from a [picture in a box's text](../pictures.md#a-picture-in-a-box), which is a Picture field with picture records.

## Versions

Org Plus sets it through the exported `_PGShowPic`. Microsoft's edition has no command for it.

## Evidence

A label setup is class `0x67` and a picture class `0x68`. The program's property `0x73` reports whether a box shows a picture, and nothing in the 1995 build asks for it.
