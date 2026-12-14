# `0x0041` Group

Starts a group: a set of boxes that share a parent box. The program calls it a "peer group".

| | |
|---|---|
| Length | 17 |
| Found in | `0x4006` |
| Required | before any other group or box record: "The peergroup structure of this file is invalid." |
| C# | `GroupRecord` |

## Layout

| Offset | Type | Field | |
|---|---|---|---|
| 0 | u16 | cb | 17 |
| 2 | u16 | **group id** | Connectors and anchors refer to groups by this id. Ids are given out as groups are made, so in a new chart they follow file order. |
| 4 | u16 | assistant-part group id | The program writes the group id here too. The reader uses it as the id of the group's assistant part. |
| 6 | i16 | **parent group id** | −1 for the root group, and for the first group of a partial copy. |
| 8 | u16 | **parent box number** | The [`0x0050`](0x0050-box-index.md) number of the parent box; 0 for the root group. |
| 10 | u16 | **box count** | The number of `0x0050` records in the `0x4007` that follows. |
| 12 | u16 | **assistant count** | How many of the group's boxes are assistants. The program only writes 0 or the whole box count: a group is all assistants or has none. |
| 14 | u8 | silent positions allowed anywhere | When set, a silent position may appear anywhere in the group, and its boxes get a marker the layout code uses. 0 in the samples; set by OrgPlus 4 on a group made only of silent positions, which the 1995 build stands in the row as boxes ([silent positions](../../rendering/rows.md#silent-positions)). |
| 15 | u8 | a group flag | Written; ignored on read. |
| 16 | u8 | **co-manager** | 1 when the group uses the co-manager layout ([style 34](../layout-styles.md)). |

The chart model these fields describe is in [the structure](../structure.md#the-chart-model).

## Reading

A group in the file can hold both ordinary boxes and assistants. The reader turns it into up to two groups in memory:

| File group | In memory |
|---|---|
| no assistants (offset 12 = 0) | one group of offset 10 boxes, plus a silent position at the end if offset 16 is set |
| all assistants (offset 12 = offset 10) | one assistant group, with the id at offset 4, of offset 12 boxes |
| mixed | an ordinary group of (offset 10 − offset 12) boxes with the id at offset 2, and an assistant group of offset 12 boxes plus an added silent position, with the id at offset 4. Boxes of type 2 go to the assistant group and all others to the ordinary one. |

- A group with no boxes creates nothing, so the records after it are an error.
- An assistant group starts with the internal style 29 until its [`0x0042`](0x0042-group-layout.md) is read.
- **Attaching.** The reader attaches each group to its parent when the next `0x0041` arrives, or the section ends. It looks the parent group up by id and finds the box numbered offset 8 in it. A missing parent box is an error. If the parent is a co-manager group, the group is attached to that group's silent position instead.

## Versions

| | Microsoft's edition | Older files |
|---|---|---|
| silent position after an all-assistant group | written as a box | not stored |
| mixed groups (some assistants) | never written | read |

A file with a [`0x0FFC`](0x0ffc-print-time-code.md) record in its global info section is treated as an older format: an all-assistant group is then given one more box than offset 10 says, because such files don't store the silent position.

## Evidence

Groups are objects of class `0x65` in the program's object table. Offsets 14 and 15 are group flags `0x20` and `0x40`.
