# `0x0087` PictureBox

Marks a box that is laid out with its template's copy without picture fields. An Org Plus feature.

| | |
|---|---|
| Length | 2 |
| Found in | `0x4007`, after the box's `0x0051` |
| Status | program only |
| C# | `PictureBoxRecord` |

## Layout

Two bytes of leftover data. Only the record's presence matters.

## What it does

A box's template is a program object identified by a class and an id. Normally it is the compiled [`0x0023`](0x0023-box-template.md), class `0x67`. When the reader sees this record after a box, it switches the box to class `0x68`: the same template [compiled without its picture fields](0x0023-box-template.md#the-copy-without-picture-fields). The program makes that copy only for a template that places a picture field, so a box marked this way whose template places none has no template to be measured with.

This is a different thing from a [picture in a box's text](../pictures.md#a-picture-in-a-box), which is a Picture field with picture records.

## Versions

Org Plus sets it through the exported `_PGShowPic`. Microsoft's edition has no command for it.

## Evidence

The groups reader (`0x48DE5F`) sets the last box's template class to `0x68` at `0x48E1BD`. The copy is made by `0x42B674` as each template is compiled. Measured in the 1995 build: `Generated/Text/FieldLabelsShadow` with a fifth field, a picture, placed by template 0 between the name and the title, and `0x0087` after its first box: that box is measured with class `0x68`, fields 0 and 1; the others with `0x67`, fields 0, 4 and 1 (`test_a_box_marked_by_0x0087_is_measured_without_its_picture_fields`). The program's property `0x73` reports whether a box's template class is `0x68`, and nothing in the 1995 build asks for it.
