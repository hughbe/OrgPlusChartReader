# The program

Internals of the 1995 build of `ORGCHART.EXE`, gathered in one place: where its routines are, and the flags, classes, properties and commands the other pages refer to. [The last section](#org-plus-for-windows-30) does the same for Org Plus for Windows 3.0's `OPW.EXE`.

The executable is mapped at its preferred base, `0x400000`, in the harness, so these addresses can be used as they are:

```bash
cd Harness && .venv/bin/python -m windowsharness.disasm 0x48B920 -n 100 --no-stop
```

```bash
cd Harness && .venv/bin/python -m windowsharness.disasm --callers 0x48B920
```

| | |
|---|---|
| File | `ORGCHART.EXE` |
| Internal name | `MSOCht32.EXE` |
| Built | 17 October 1995 |
| Exports | 127 named functions |

## Routines

### Saving

| Address | Routine | Page |
|---|---|---|
| `0x46EA6A` | `WriteRecord(file, id, length, data)`: every record goes through it. 104 call sites. | [container](../format/container.md) |
| `0x46EE16` | save set-up: takes the canvas defaults from the starting group's first box | [structure](../format/structure.md#defaults) |
| `0x469770` | the GLOBALINFO writer | [`0x0FFD`](../format/records/0x0ffd-global-info.md) |
| `0x4E14D9` | reads the default printer, `WIN.INI`'s `[windows] device=`, which the page setup saves | [`0x0022`](../format/records/0x0022-page-setup.md) |
| `0x46AA85` | the font table writer | [fonts](../format/records/0x0025-0x009c-fonts.md) |
| `0x46FEB2` | the layout-style table for writing (internal to file) | [layout styles](../format/layout-styles.md) |
| `0x469CDD` | writes preserved objects (class `0x6F`) as `0x1000 + n`, stopping at the first *n* ≥ 1000 | [preserved](../format/records/0x1000-preserved.md) |
| `0x46D162` | writes a `0x0056` from a line segment: flag `0x400` dotted, `0x1000` dashed, `0x800` no line, else solid | [`0x0056`](../format/records/0x0056-line.md) |
| `0x46B95B` | the group writer's loop over its line segments (count `+0x9C`, offset `+0xA0`, 20 bytes each), writing those `0x46F6D2` finds differ from the default | [`.ORG`](../format/org.md#assistants) |
| `0x46FC48` | before writing the groups, counts the boxes the save numbers into `0x53166C`, numbering them with `0x46FD2F` | [`0x0050`](../format/records/0x0050-box-index.md#numbering) |
| `0x46FD2F` | numbers a group's positions, silent ones included, then its child groups in the order of the positions they hang from | [`0x0050`](../format/records/0x0050-box-index.md#numbering) |
| `0x46F7CF`, `0x46F9CA` | build the save's field tables; the second lists the defined fields in order of number at `0x52DC20` (count `0x52C348`) | [`0x0023`](../format/records/0x0023-box-template.md#saving) |
| `0x4694A2` | a field's place in the `0x46F9CA` table, or -1 | [`0x0023`](../format/records/0x0023-box-template.md#saving) |
| `0x46EB64` | writes a template from its compiled lines: markers, fields with `09`, `02` and `03`, `06` and one `00` | [`0x0023`](../format/records/0x0023-box-template.md#saving) |
| `0x49BC3A` | gives each box the template of the fields it fills, adding the templates the chart lacks | [`0x0023`](../format/records/0x0023-box-template.md#saving) |
| `0x46B5CF` | the group writer: `0x0041`, `0x0042`, `0x0093` where it differs, the boxes, the lines, then the groups below; leaves out a co-manager group's last position | [`0x0050`](../format/records/0x0050-box-index.md#numbering) |
| `0x46D40F` | the box writer: `0x0050`, `0x0051`, `0x0087`, `0x0088`, `0x009A`, the border, shadow and layout, then the texts unless the box is silent | [`0x0051`](../format/records/0x0051-box.md) |
| `0x46D863`, `0x46DAD9` | write a box's texts and their styles; the second starts a hidden box's first text style with `0x29` in a group of file style 6 | [`0x0061`](../format/records/0x0061-text-style.md#date-codes) |
| `0x46AC46` | writes a `0x0053` from a box entry: the style from `+0x7C`, the edges from the shadow type and rooms, the line style from `+0x94` | [`0x0053`](../format/records/0x0053-border.md) |
| `0x46AF29`, `0x46B191` | write a box's `0x0092`, and its `0x0054` when it differs from the default | [`0x0092`](../format/records/0x0092-shadow.md), [`0x0054`](../format/records/0x0054-box-layout.md) |
| `0x46C36C` | the shape writer: shapes from the last drawn to the first, skipping type 7 | [`0x0083`](../format/records/0x0083-shape.md) |
| `0x46B07D`, `0x46B147` | write a shape's border, through a box entry of kind 0 and `0x46AC46`, and its shadow | [shapes](../rendering/shapes.md#borders) |
| `0x46C147`, `0x46C167`, `0x46C217` | for a drawn line, whether its shadow differs from the default at `0x52DD40`, and its arrowheads; a shape's anchor | [`0x0083`](../format/records/0x0083-shape.md) |
| `0x46E4C8` | writes a picture's data and its `0x0080`, sized from the shape's grown rectangle + 12 | [shapes](../rendering/shapes.md#pictures) |
| `0x4C0880` | the checksum routine | [container](../format/container.md#footer) |
| `0x51C8B1` | the embedding save: writes the `ORGPLUS.4` block into a `CONTENTS` stream | [`0x0091`](../format/records/0x0091-embedded-size.md), [embedded charts](../format/embedding.md) |
| `0x51C6D4` | reads an embedded chart from a stream: drops 4 bytes for an OLE 1 object, then a length of at least 12 and the chart | [embedded charts](../format/embedding.md) |
| `0x51D02E` | `Embed Source`: saves the chart into a host's storage as `CONTENTS`, with the class and user type | [embedded charts](../format/embedding.md) |
| `0x51DCC8`, `0x51DD83`, `0x51DE7C` | the object's `IPersistStorage::InitNew`, `Load` (from `CONTENTS`, or else `\x01Ole10Native`) and `Save` | [embedded charts](../format/embedding.md) |
| `0x51EFD5` | `IOleObject::SetExtent` | `0x0091` |

### Opening

| Address | Routine | Page |
|---|---|---|
| `0x4920FD` | reads a shape's `0x0083`: converts each edge with `0x495134` and puts the edges in order | [shapes](../rendering/shapes.md#where-a-shape-starts) |
| `0x4972CB`, `0x4973FD` | a shape handler's commands 10 and 9: read its border and shadow with the box routines `0x496232` and `0x49607A` | [shapes](../rendering/shapes.md#borders) |
| `0x48B920` | the OPX loader | |
| `0x48C2BD` | the header check | [versions](../format/records/0x0002-0x0003-version.md) |
| `0x4974E2` | the checksum check | [container](../format/container.md#footer) |
| `0x4DDBDF` | lists the installed fonts with `EnumFontFamiliesExA`, one entry per face and character set (callback `0x4DD9AD`); the font table points into the list | [fonts](../format/records/0x0025-0x009c-fonts.md) |
| `0x494089` | the record-header reader, shared by 21 reader functions | |
| `0x496232` | the border reader, with the border-style and shadow-summary tables | [`0x0053`](../format/records/0x0053-border.md) |
| `0x496F65` | the layout-style table for reading (file to internal) | [layout styles](../format/layout-styles.md) |
| `0x4911BF` | the `0x0085` reader | [`0x0085`](../format/records/0x0085-picture-data.md) |
| `0x44803B` | the shape loader's minimum-size check | [`0x0083`](../format/records/0x0083-shape.md#minimum-size) |
| `0x49A311` | the conversion of a chart from another edition; sets `+0x2A` to 3, turning fitting to pages off after the open fitted the chart | [versions](../format/versions.md#opening-a-chart-from-another-edition) |
| `0x4997F1` | picks the four fields the conversion keeps | [versions](../format/versions.md#the-four-fields-kept) |
| `0x499657` | appends a template's fields to the conversion's four, those `0x49A861` passes | [versions](../format/versions.md#the-four-fields-kept) |
| `0x49A861` | whether a field is defined and of kind 0, for the conversion's four | [versions](../format/versions.md#the-four-fields-kept) |
| `0x4999DF` | writes the conversion's new template 0, adding new fields to make four | [versions](../format/versions.md#the-four-fields-kept) |
| `0x499E67` | empties the texts of the fields a box's own template didn't show | [`.ORG`](../format/org.md#importing) |
| `0x49B1F1` | the conversion's spacing check: a group's spacing against the defaults | [versions](../format/versions.md#the-spacing) |
| `0x42A1AF` | sets a group's spacing to the defaults, with a stacking gap of 0 | [versions](../format/versions.md#the-spacing) |
| `0x4D34C8` | the pagination, which stores a centred chart's anchor y | [page](../rendering/page.md#the-saved-anchor-y) |
| `0x498AE4` | the print-time-code conversion | [`0x0FFC`](../format/records/0x0ffc-print-time-code.md) |
| `0x49C6F9` | the message helper | `0x0FFC` |
| `0x4BF56D` | installs the table of seven `IOP*` and `IA*` readers | [older formats](../format/versions.md#older-formats) |
| `0x485460` | `IOPSetUp`: the `.ORG` reader's state and default field table | [`.ORG`](../format/org.md) |
| `0x485922` | `IOPInit`: reads the `.ORG` header and items | `.ORG` |
| `0x4852E0` | splits the `.ORG` header | `.ORG` |
| `0x485699` | copies a `.ORG` field name without `<` and `>` | `.ORG` |
| `0x485720` | the `.ORG` paper-size table | `.ORG` |
| `0x4853DF` | maps `.ORG` font-style digits | `.ORG` |
| `0x4873B8` | `IOPGetRec`: reads a `.ORG` record | `.ORG` |
| `0x486DC7` | formats a `.ORG` amount | `.ORG` |
| `0x489243` | `IOPBuildTree`: links `.ORG` records into the tree | `.ORG` |
| `0x489423` | `IOPTerm` | `.ORG` |
| `0x4898C8` | builds a template from the `.ORG` field settings | `.ORG` |
| `0x48A1E0` | `IOPLayout`: makes the `.ORG` templates | `.ORG` |
| `0x48A181` | clears from a `.ORG` template's amounts those items `0x75`–`0x7A` leave out at a level | [`.ORG`](../format/org.md#templates) |
| `0x48B10D` | walks the imported tree giving each box its `.ORG` template by its group's style and depth | [`.ORG`](../format/org.md#templates) |
| `0x48B565` | `IOP_GetLevel`: a group's level (`+0x3C`), whose largest is the chart's deepest level | [`.ORG`](../format/org.md#templates) |
| `0x48B595` | `IOPCleanup`: drives the template walk `0x48B10D` with the deepest level | `.ORG` |
| `0x488D6B` | the `.ORG` tree builder, called from `0x48933B`; gives boxes a template by their group's set style at `0x489049` | [`.ORG`](../format/org.md#templates) |
| `0x4BD2D2` | walks an imported chart's groups, each after the groups below its boxes, acting on marker lines | [`.ORG`](../format/org.md#marker-lines) |
| `0x4BCCE0` | an `@` or `]` marker line: keeps the frame's first line, else takes the field out | `.ORG` |
| `0x4BCEA4`, `0x4BCF76` | a `>` marker line: makes the text list of boxes below the box | `.ORG` |
| `0x4BDBF0` | the table of fields used at each level, assistants apart | `.ORG` |
| `0x4BE013` | makes each level's templates from that table | `.ORG` |
| `0x4BF66D` | drives an import through the reader table; shows its errors | [text](../format/text.md) |
| `0x482880` | `IAuserSetUp`: asks whether records name their managers, and shows `PASTEDLG` | [text](../format/text.md#matching-columns) |
| `0x482A83` | `IAinit`: counts each record's fields, quote-aware | [text](../format/text.md#the-number-of-fields) |
| `0x483712` | `IAgetRec`: reads a text record, its quotes, NULs and 3000 bytes; a 32nd field overruns its table of offsets | [text](../format/text.md#columns) |
| `0x483CD2`, `0x483EC5` | keep and check a text record's 3000-byte count | [text](../format/text.md#the-3000-bytes) |
| `0x483628` | composes a field's or name's text from its columns, with a cap | [text](../format/text.md#the-fields) |
| `0x483484` | finds a text record's group: the first of its manager's name with fewer than 100 boxes | [text](../format/text.md#the-tree) |
| `0x48463B` | `IAbuildTree`: places the text import's groups | [text](../format/text.md#the-tree) |
| `0x4843FB` | gives each box the first unplaced group of its name | [text](../format/text.md#the-tree) |
| `0x4D8725` | the `OPWPASTELIST` control's window procedure: button down `0x4D763F`, move `0x4D8030`, up `0x4D869A`, `WM_VSCROLL` `0x4D8942` | [text](../format/text.md#matching-columns) |
| `0x4E4CE0` | scrolls a window by its scroll bar through its DC's viewport origin | [text](../format/text.md#matching-columns) |
| `0x523F8A` | the entry point (the C runtime's `WinMainCRTStartup`); its exception filter `0x527273` (`_XcptFilter`) leaves an access violation to `UnhandledExceptionFilter`, and its handler `0x5240CB` ends the process | [text](../format/text.md#columns) |
| `0x4BF3F5` | finds the first box with no subordinates | [text](../format/text.md#the-tree) |
| `0x4281FA` | attaches a group below a box: marks the parent stale, refuses a subtree over 50 deep (`0x68`) or one hung below itself (`0x69`), sets the child's parent and its flag `0x40` from the parent's `0x20`, grows the depths (`0x427C9D`), gives the parent entry the group, its enclosing (styles 19, 28) and its chain flag `0x100` (styles 24, 26, 32), moves a group already there below the new group's first box, and sets depth and level (`0x427FCA`). Ported in `GroupReader` | [text](../format/text.md#the-tree), [groups](../rendering/groups.md#reading-the-groups) |
| `0x427C9D` | sets the depth below an entry (`+0x04`) and the group's contour depth (`+0x94`), growing the block by 16 bytes a level, then its parent's, up to the top | [groups](../rendering/groups.md#reading-the-groups) |
| `0x427FCA` | sets a group's depth (`+0x38`) and level (`+0x3C`) and those of the groups below, counting each box in its level (`0x427918` → `0x419A8B`) | [groups](../rendering/groups.md#reading-the-groups) |
| `0x419A8B` | counts a box in its level's shared width and height: the first box sets a size, a box not yet measured clears it to be worked out again. Ported as `Levels.Add` | [groups](../rendering/groups.md#reading-the-groups), [box size](../rendering/box-size.md#shared-sizes) |
| `0x41A372` | takes a box out of its level's shared sizes, the table ending at its last level with boxes. Ported as `Levels.Remove` | box size |
| `0x4291AF` | takes a subtree's boxes that share their width out of their levels (`0x41A372`); it tests the width flag twice. Ported as `Levels.RemoveSubtree` | box size |
| `0x484776` | `IAterm` | text |
| `0x484904` | `IALayout`: defines the text import's fields | [text](../format/text.md#the-fields) |
| `0x47566D`, `0x474064`, `0x474282` | resize a block; refuse more than `0xFFDC` bytes with error `0x1F` | [text](../format/text.md#the-programs-limits) |
| `0x4E74BD` | how many characters of a text fit a width, for the wrapping loop at `0x4E8390`: a binary search, one more character when its middle fits. Ported in `TextControl` | [text](../format/text.md#evidence), [the text control](../rendering/text-control.md#laying-out-the-lines) |
| `0x484F1A` | gives the text import's groups their styles by depth | [text](../format/text.md#styles) |
| `0x485060` | `IACleanup`: removes the manager's fields | [text](../format/text.md#the-fields) |
| `0x4D9D6A`, `0x4D992F` | store and remove a field definition | [text](../format/text.md#the-fields) |
| `0x4BDACA` | the `)` test, for internal styles `0xE` and `0x21`, which no import has | `.ORG` |
| `0x417E0C` | splits a group's assistants off: copies the group, takes the assistants out of the copy and the other boxes out of the group (`0x417C0F`), and hangs the copy below a silent position last | [`.ORG`](../format/org.md#assistants) |
| `0x40C548` | takes an imported or converted chart's hidden boxes out, a group at a time after the groups below it; `0x408ED3` then moves the assistants of hidden boxes. Any error (`[ebp-0x34]`, such as `0xB` from looking up a lost group at `0x40CC22`) ends every group at once, deletes undone | [`.ORG`](../format/org.md#hidden-boxes) |
| `0x4191F5` | puts a group's boxes into another group at a place (−1 for the end), with their lines | [`.ORG`](../format/org.md#moving-lines) |
| `0x4294D2` | deletes a run of boxes from a group: moves its line segments, then resizes them | [`.ORG`](../format/org.md#moving-lines) |
| `0x426956` | moves a group's line segments for boxes taken out or put in, copying a source group's | [`.ORG`](../format/org.md#moving-lines) |
| `0x42799D` | resizes a group's line segments to 4*k* + *k*/2 + 4; when the count changes the layout counts them all. A grow sets only the new segments' flags | [`.ORG`](../format/org.md#moving-lines) |
| `0x46F6D2` | whether a line segment differs from the default: its style bits `0x1C00` and its pen | [`.ORG`](../format/org.md#evidence) |
| `0x533698` | stores Windows's major version at start-up | [fonts](../format/records/0x0025-0x009c-fonts.md) |

### The text control

| Address | Routine | Page |
|---|---|---|
| `0x4F230D` | `TENProc`, the window procedure of class `TENClass`, the text control. Its state is a global handle in the window's first long. Ported as `TextControl` | [the text control](../rendering/text-control.md) |
| `0x4E59F0` | message `0x470`: takes a text object, fetches its runs' fonts, merges its runs, lays it out | [the text control](../rendering/text-control.md#taking-a-text) |
| `0x4E61FA`, `0x4F05E5` | message `0x471`: gives the selection back, or with `0x400` the whole text as an object, written by `0x4F05E5`, or none when it would be over 32,767 bytes | [the text control](../rendering/text-control.md#reading-it-back) |
| `0x4F1D4F` | message `0x472`: the width and its limit | the text control |
| `0x4F125F` | message `0x46A`: the alignment; realigns the lines with `0x4F2CED` | the text control |
| `0x4F2016`, `0x4EE9A2`, `0x4EF9F1` | messages `0x478` (select), `0x47A` (delete) and `0x47B` (insert an object or a string) | the text control |
| `0x4E794D` | a run's two fonts and metrics; a text shadow adds to its height and ascent | [the text control](../rendering/text-control.md#taking-a-text) |
| `0x4DEB14` | makes a font from a face index through the document's face map and font list, at −2 × the size; an index past the map is entry 0, and an entry of −1 reads before the list | [text](../rendering/text.md#faces) |
| `0x494F52` | reads a font name (`0x0025`) into the face map: by name and character set, by name, then through the aliases | [text](../rendering/text.md#faces) |
| `0x494AA0` | the aliases for a face that isn't installed, then the last font of the wanted character set | [text](../rendering/text.md#faces) |
| `0x4DDF8C`, `0x4DE01E` | a face's place in the font list by name, and by name and character set | [text](../rendering/text.md#faces) |
| `0x4DE3BF` | a font list entry's slot in the cache of fonts made, kept at the entry's `+0x48` | [text](../rendering/text.md#faces) |
| `0x49517E` | the open's sizing (`0x43F494`) and layout (`0x4375BE`) of the chart, and the message when either fails | [groups](../rendering/groups.md#the-order-of-the-layout) |
| `0x4ED09F`, `0x4ED01F`, `0x4ECD49` | merges neighbouring runs of one format, and drops an empty last run | the text control |
| `0x4F03B0` | the widest word, the last word one wider: it adds `GetTextExtentPointA`'s result | [the text control](../rendering/text-control.md#slips-the-program-makes) |
| `0x4F32A4` | measures characters of the text, by `GetTextExtentPointA` | the text control |
| `0x444283` | the name formatter's words, at most 25, and where the last name starts; with `0x443AC0` (a Roman numeral), `0x443B4C` (two-word particles) and `0x443D1C` (one-word particles) | [name formats](../format/name-formats.md#step-1-split-the-name) |
| `0x44448F` | the name formatter's four parts: last name, first name, middle and suffix | [name formats](../format/name-formats.md#step-1-split-the-name) |
| `0x444CF5`, `0x44486D` | add up to four parts to the end of the text, as they are or as initials, with their separators; then delete the typed text | [name formats](../format/name-formats.md#step-2-rebuild-it) |

### Sizing and layout

| Address | Routine | Page |
|---|---|---|
| `0x44C91D` | sizes a text box to its text in a text control, its growth limited by the page or by 32,700 | [shapes](../rendering/shapes.md#size) |
| `0x44D702` | the inset of a rounded or octagonal text box: the inside's smaller side × the shape ratio × 0.3 or 0.5, or the form for a grown box | [shapes](../rendering/shapes.md#size) |
| `0x447AB0` | half a rectangle's width and height, which `0x4D4060` uses to move an anchored shape's offsets | [shapes](../rendering/shapes.md#kept-on-the-page) |
| `0x43F494` | the sizing driver: makes a text control 32,000 wide (`0x43F7F3`), walks the groups, works shrunk levels out again, then measures the boxes of changed levels again, twice. Ported as `GroupLayout.Size` | [box size](../rendering/box-size.md#how-the-program-sizes-boxes) |
| `0x440070` | in the sizing driver: walks a group and the groups below it, measuring the boxes marked (entry `+0x2C` bit 2) or every box, going into the groups below marked (bit 8), and no deeper than a given level | box size |
| `0x440DAD` | the box measure; a measured text that isn't stored leaves the field its old text ([a measure too large to keep](../rendering/box-size.md#how-the-program-sizes-boxes)). Ported as `GroupLayout.MeasureBox` | box size |
| `0x440B25` | in the measure: the face, size, style and colour a text's runs share | box size |
| `0x44092D` | in the measure: the width of a field's label and ": " (`0x531158`), by `GetTextExtentPointA` in the first run's font, with its shadow. Ported as `TextControl.LabelWidth` | [the text control](../rendering/text-control.md#field-labels) |
| `0x4F2CED` | aligns a text's lines in a width: right (2), centred (6) or left | box size |
| `0x4D96E6`, `0x4D9D6A` | a text object in a collection (a box's texts, document object `0x66`, or the document's fields, 100 `0x67`, whose handle is at `0x5310E4`) by index, up to 31; and storing one in the slot's place or after the last, at most 30,000 bytes in all | [groups](../rendering/groups.md#reading-the-texts) |
| `0x4428CF` | in the measure: the 18-unit minimum text width | box size |
| `0x442CA2` | in the measure: the second pass for a shaped box | box size |
| `0x442F2B` | in the measure: places each line's fields, a share and a gap at a time | [text](../rendering/text.md#several-fields-on-a-line) |
| `0x42A5D6` | the gap after each field of a box's lines, outside the frame and in it; from `0x42A711`, which lines inside the box are drawn, counting the frame's lines from `+0x24` to the smaller of `+0x28` and `+0x30` (`0x42A7E6`: only the frame's lines lose their line-after flags or gain gaps of 4; `0x42A9BD`: a line under the frame's last line only in a frame of one); `0x42A65C` and `0x42A6B1`, for each template line outside the frame, set the first field's gap to 1 and the next field's to 0, writing past the fields into the template lines' rooms (the room the program overwrites) | [text](../rendering/text.md#several-fields-on-a-line) |
| `0x49424E` | compiles a box template (`0x0023`) into its object of class `0x67`: reads the instructions into 20-byte field entries (`+0` gap, `+4` line-under, `+8` line-after, `+0xC` field, `+0x10` flags) and 24-byte line entries (`+0` room, `+4` first field, `+8` count); the markers' lines at `+0x24` (`0x4946FE`) and `+0x28` (`0x49470C`); stores them with `0x42A3A3` and `0x42B30C`, spaces them with `0x42A5D6` again, and has `0x42B674` make the copy without picture fields. Called for each record of `0x400A` by `0x48D15F`. Ported as `TemplateLayout.Compile` | [`0x0023`](../format/records/0x0023-box-template.md#compiling) |
| `0x42A3A3`, `0x42B30C` | store a compiled template's fields and its lines, moving what follows and resizing the block; the second spaces the fields with `0x42A5D6` | [`0x0023`](../format/records/0x0023-box-template.md#compiling) |
| `0x42B674`, `0x42B57D` | when a template places a field whose definition is a picture (type 1 in object 100, `0x67`), copies it to class `0x68`, empties the picture fields' places and compiles the copy with `0x42AA07` | [`0x0023`](../format/records/0x0023-box-template.md#compiling), [`0x0087`](../format/records/0x0087-picture-box.md) |
| `0x442714` | in the measure: adds each line showing text, with its room, to the box's height and to the frame's when it is between `+0x24` and `+0x28`; `0x4428F8` takes the frame as 9 tall when it holds none | [text](../rendering/text.md#lines-outside-the-markers) |
| `0x432FAE` | in the box painter: the x of a line after a field, the field's place plus its share | [lines inside boxes](../rendering/drawing.md#lines-inside-boxes) |
| `0x442F2B`, `0x4434BC` | in the measure: places the box's lines with the room under empty rows, and sets the frame it is drawn by (`+0xE4`..`+0xF0`) from where the markers' lines fall; the top is left unset when the box shows no lines | [lines inside boxes](../rendering/drawing.md#lines-inside-boxes) |
| `0x4323A3` | in the box painter: draws the frame from the box's top + `+0xE8` to its top + `+0xF0` | [lines inside boxes](../rendering/drawing.md#lines-inside-boxes) |
| `0x42A8A6` | gives a field with a line after it a gap of 4 when the frame's rows all hold the same number of fields | [several fields on a line](../rendering/text.md#several-fields-on-a-line) |
| `0x432886` | in the box draw: sets the window origin to a field's place before drawing it | [text](../rendering/text.md#several-fields-on-a-line) |
| `0x440CD6` | the corner allowance of a shaped box: its third argument is the side, which Ghidra drops | box size |
| `0x44050A` | the table of levels: each level's width and height, the box that set them and changed flags; a box that widens a level gives the width to the levels above but the top | box size |
| `0x43F098` | in the sizing driver: works a level out again from its boxes when the box that set it shrank, and gives the result to every level above, the top included | [box size](../rendering/box-size.md#stacked-boxes) |
| `0x421A80` | lays a group out and, when an enclosing box in it grew (the row routine returns 107), sizes it again and lays it out again; at a top group, does the same when any level changed (`0x4374AB`). Each retry passes the same boxes, not forced. Ported as `GroupLayout.LayOutRows`, the sizing left to a subclass | [groups](../rendering/groups.md#the-order-of-the-layout), box size |
| `0x4374AB` | whether any level in the table of levels changed or shrank. Ported as `GroupLayout.SizingPending` | box size |
| `0x441B1E` | lays the formatted name into the Name field's companion | [field definitions](../format/records/0x0010-0x0012-field-definitions.md) |
| `0x444E40` | the name formatter: copies the text, capitalises the last name and adds each format's parts. Ported as `TextControl.FormatName` | [name formats](../format/name-formats.md#how-the-program-rebuilds-a-name) |
| `0x42AA07` | rebuilds a compiled template without its empty places: a place with no field outside the frame goes when it starts its line and the next is also empty, taking the frame's first line back one when above it; one in the frame goes unless the frame shows nothing else; a line left with no field goes. It spaces the frame's lines as `0x42A5D6` does, from the frame's first and with a frame of one taken as having lines after fields, then stores them. On a template with no rows it reads the template's header as its row table (see [`.ORG` marker lines](../format/org.md#marker-lines)) | [`0x0023`](../format/records/0x0023-box-template.md#compiling) |
| `0x49C325` | gives every box template 0, unless it is flagged `0x80` or has none; called by the open at `0x48C0E8` when the writer id is 4 (`0x531898` clear) | [text](../rendering/text.md#which-lines-a-box-has) |
| `0x48DE5F` | reads the groups section (`0x4006`), its handlers dispatched at `0x48E9CF` (the table at `0x48EA23` holds `0x0051` to `0x0056`); on a `0x0087` after a box, gives the box the template class `0x68` (`0x48E1BD`). Ported as `GroupReader` | [`0x0087`](../format/records/0x0087-picture-box.md), [groups](../rendering/groups.md#reading-the-groups) |
| `0x53187C` | the buffer the open builds every text object in; cleared as the open starts | [groups](../rendering/groups.md#reading-the-texts) |
| `0x48EC20` | starts a text in the buffer from the defaults (`0x53163C` to `0x531660`, shadow `0x52DDC0`) | [groups](../rendering/groups.md#reading-the-texts) |
| `0x46EE16` | sets up a new or opened document: the text defaults (wrapped, centred, 12 points, black), the line and its shadow | [groups](../rendering/groups.md#reading-the-texts) |
| `0x48DBF4` | reads the canvas's text style section (`0x4010`) as a text and makes it the defaults | [groups](../rendering/groups.md#reading-the-texts) |
| `0x48FE71` | reads a text style section into the buffer: run properties at a character, the text's own properties, a date code | [groups](../rendering/groups.md#reading-the-texts) |
| `0x48FCFE` | adds a run after the last, moving the characters along | [groups](../rendering/groups.md#reading-the-texts) |
| `0x48FDB8` | a text style's font: the index when the document has a font there, else its first font | [groups](../rendering/groups.md#reading-the-texts) |
| `0x4978E0` | a text shadow's kind: 0, 1 and 2 kept, 7 and 8 to 3 and 4, others 1 | [groups](../rendering/groups.md#reading-the-texts) |
| `0x4D966B` | a text object's size: at least its header, lines, runs, data and characters, rounded to even | [groups](../rendering/groups.md#reading-the-texts) |
| `0x493749` | reads the field definitions; an amount field is read as text and sets `0x531870` | [groups](../rendering/groups.md#reading-the-texts) |
| `0x4936F3` | the first field with no definition, a name field's companion | [groups](../rendering/groups.md#reading-the-texts) |
| `0x48EDB9` | reads the title section (`0x4009`) into document object 100, `0x66` | [groups](../rendering/groups.md#reading-the-texts) |
| `0x48F171` | reads a box's texts (`0x4008`) into its document object `0x66` | [groups](../rendering/groups.md#reading-the-texts) |
| `0x4911BF`, `0x490EC6`, `0x49145F` | read a picture field's chunks (`0x0085`; `0x0081` with `0x0082`) as store objects of class `0x6E`, `0x6D` or `0x6C`, and its size (`0x0080`) | [groups](../rendering/groups.md#reading-the-texts) |
| `0x475DF5` | the first of a run of new ids in a class of store objects: one past the class's highest, or 0 | [groups](../rendering/groups.md#reading-the-texts) |
| `0x42BA58` | the paint walk: a group's origin is its parent's plus where the line leaves the parent box less its stem, and down its joining line and level top; draws a group's lines, then each box after the subtree below it (the lines last in styles 4, 9, 14 and 33), leaving out what is outside the area; loads a box's texts only when its entry's `+0x2C` has 0x10 | [groups](../rendering/groups.md#drawing-the-groups) |
| `0x42B740` | draws a chart for printing and the OLE picture: sets the painters and starts the paint walk at the anchor (`+0x6E`, `+0x72`) | [groups](../rendering/groups.md#drawing-the-groups) |
| `0x437ADB` | sets the walks' line painter, box painter and mode (`0x531088`, `0x53108C`, `0x531094`, `0x531098`) | [groups](../rendering/groups.md#drawing-the-groups) |
| `0x4379E0`, `0x437A80` | move the DC's window origin to a group's origin, offsetting the area to match, and back | [groups](../rendering/groups.md#drawing-the-groups) |
| `0x438BF4` | the selection walk: as the paint walk, with the selection routines as its painters, a group's lines after its boxes, and each subtree's counts totalled in the entries' `+0x08` and `+0x0C` | [groups](../rendering/groups.md#drawing-the-groups) |
| `0x4347A6` | the line painter, `CHFDrawPGLines`: a group's segments with their shadow, and a stack's frame | [groups](../rendering/groups.md#drawing-the-groups) |
| `0x4E6261` | the text control's `WM_CREATE`: its state, and an empty text whose run comes from the creation block | [the text control](../rendering/text-control.md) |
| `0x48CA3B` | reads the canvas section (`0x4003`): keeps its `0x0053`, `0x0054` and `0x0092` at `0x52DD60`, `0x52DD90` and `0x52DDB0`, its `0x0056` as the segment template `0x52DD70` with the pen `0x531654` and colour `0x531658`, its `0x0093` at `0x52DD40`, and the top group's id (`0x0024`) at the document's `+0xDE` | [groups](../rendering/groups.md#reading-the-groups) |
| `0x4957A4` | makes a group's block: its own boxes, or its assistants (style 29) with a silent position after them; each entry from the canvas's defaults; `+0x40` set to 2 | [groups](../rendering/groups.md#reading-the-groups) |
| `0x495E7E` | reads `0x0042` into a group: stem offset `+0x6C`, the drop above `+0x70`, the style (`0x496F65`), where the parent goes `+0x68`; then the canvas's spacing | [groups](../rendering/groups.md#reading-the-groups) |
| `0x495F50` | sets a group's spacing from a `0x0054`; a stacking style also takes the stacked gap at `+0x88` and lists its boxes (`0x436A37`) | [groups](../rendering/groups.md#reading-the-groups) |
| `0x496B97` | reads a box (`0x0051`) into its entry: a silent position where the group allows one (else `0x5EB`), or a new box object; its flags, the space before, the template | [groups](../rendering/groups.md#reading-the-groups) |
| `0x49607A` | reads a shadow (`0x0092`) into an entry: type at most 9, offsets, and the room beside the box (`0x425F90`) | [groups](../rendering/groups.md#reading-the-groups) |
| `0x425F90` | the room a shadow takes beside its box, by type | [groups](../rendering/groups.md#reading-the-groups) |
| `0x496A28` | reads a box size (`0x0054`) into an entry | [groups](../rendering/groups.md#reading-the-groups) |
| `0x496A63` | applies a line (`0x0056`) to a segment's flags: `0x800` for no line, `0x400` for style 3, `0x1000` for style 4 | [groups](../rendering/groups.md#reading-the-groups) |
| `0x491548` | reads a group's lines section (`0x400C`): each line to its segment, the first's pen and colour to the group; `0x0088` selects a segment, `0x0094` (`0x491EA9`) sets its arrow | [groups](../rendering/groups.md#reading-the-groups) |
| `0x496181` | reads a line shadow (`0x0093`); its type through `0x49798D` (0, 1, 2, 7 and 8 to 0 to 4, others 1) | [groups](../rendering/groups.md#reading-the-groups) |
| `0x48DD1C` | finds a group's parent entry by the box's number (`+0x6C`), or a chain's last; error `0x5EA` when not found | [groups](../rendering/groups.md#reading-the-groups) |
| `0x496E3B` | hangs a group read from the file below its parent box (`0x4281FA`), clearing `+0x2C` first | [groups](../rendering/groups.md#reading-the-groups) |
| `0x492054`, `0x491F42` | read an anchor (`0x0097`) and count it on the box's entry (`+0x90`) | [groups](../rendering/groups.md#reading-the-groups) |
| `0x4C46A8` | fills the table of style routines (`0x52DE00`); styles it leaves out have no routine | [groups](../rendering/groups.md#the-order-of-the-layout) |
| `0x438703` | the column styles' routine: relists the boxes (`0x436A37` for stacking styles, `0x436AE9` otherwise), sizes them again when any changed, and lays the group out in columns, as many across as `0x4383F0` says | [groups](../rendering/groups.md#the-order-of-the-layout) |
| `0x436A37`, `0x436AE9` | mark the boxes that go in or out of a stack to be measured again. Ported as `GroupLayout.Relist` | [groups](../rendering/groups.md#the-order-of-the-layout) |
| `0x4E7BE0` | the text control's line layout: word by word across runs, each line written by `0x4E6FB1`. Ported in `TextControl` | [title parts](../format/records/0x0026-title-part-index.md), [the text control](../rendering/text-control.md#laying-out-the-lines) |
| `0x421E72` | the row layout routine (`CHBHorizHandler`); error `0x67` when a group passes 2880 × 2160 or a row's width so far passes 2880. Ported as `GroupLayout.Row` | [groups](../rendering/groups.md#the-row-routine), [rows](../rendering/rows.md) |
| `0x4375BE` | the top of the layout: sets the gap between subtrees (`0x5310D0`) from its third argument, the document's `+0x1D2`, makes a top chain style 25 (`0x437669`) and lays the top group out through the style table | [groups](../rendering/groups.md#the-order-of-the-layout) |
| `0x48D237` | reads `0x0020`: the character set (offset 14), the gap between subtrees (offset 20), kept in the document at `+0x1D2` (`0x48D320`) in view units (`0x495134`), and the title and footer side widths (offsets 24 and 28) at `+0xA6` and `+0xAA` | [`0x0020`](../format/records/0x0020-page-info.md#the-gap-between-subtrees) |
| `0x52DE00` | the table of style routines, by internal style: `0x438614` for the row styles, `0x438703` for the column styles | [groups](../rendering/groups.md#the-order-of-the-layout) |
| `0x438614` | the row styles' routine: sizes the group again when `0x436AE9` says to, then lays it out with `0x421A80`, boxes 0 to 100 | [groups](../rendering/groups.md#the-order-of-the-layout) |
| `0x4360FD` | puts a row on top of its contour: the row's step and, above it, the stem's; a staggered row's lower boxes' step | [groups](../rendering/groups.md#the-row-routine), [contours](../rendering/contours.md) |
| `0x42B99F` | a box's shape (`+0x120`), or none in styles 4, 9, 13, 14, 18, 19, 28 and 33 and for a box that encloses its group | [groups](../rendering/groups.md#the-row-routine) |
| `0x41D011` | the column layout routine (`CHBColumnHandler`): lays out each column of a row with `0x421A80` (`0x41DA63`, `0x41DB07`), then spreads the columns and draws their lines; error `0x67` when the column passes 2160 down or the group 2880 either way. In a chained style it sets up the link after the boxes, even in a group with none, where the writes land in the group's own block. Ported as `GroupLayout.Column`, the stray link as `GroupLayout.StrayLink` | [groups](../rendering/groups.md#the-column-routine), [columns](../rendering/columns.md) |
| `0x41DD45`, `0x41F52F` | in the column routine: the `OffsetRect` calls that place the last row and move the right column | columns |
| `0x420715` | in the column routine: the stack frame's band | [stacks](../rendering/lists-and-stacks.md) |
| `0x41CDD0` | the frame's margins round a stack: *W*, with the parent's shadow's room on its side; the parent box's room inside its border (`0x43833A`) and its `+0x104`, or the first box's room and its lines' room (`0x421DB4`) | [stacks](../rendering/lists-and-stacks.md#enclosed-stack-style-19) |
| `0x421343` | in the column routine: centres each box of a stack in its group by its reaches, halves toward zero | [stacks](../rendering/lists-and-stacks.md#enclosed-stack-style-19) |
| `0x4203E7`–`0x420439` | in the column routine: an enclosed stack's hairline (style 19) or divider (33), a segment from *W* − *k* to *F* − *W* of the frame | [stacks](../rendering/lists-and-stacks.md#enclosed-stack-style-19) |
| `0x4213C7` | in the column routine: places an enclosed stack's box in its group, −*k* to *F*, by its reaches and the margin | [stacks](../rendering/lists-and-stacks.md#across-1) |
| `0x436918` | sets one of a group's line segments: y1, y2, x1, x2, then its flags (`+0x10`): `0x4000` from the 7th argument, the 8th OR'd in after clearing `0x2003`; bits 1 and 2 clip the segment at its start and end | stacks |
| `0x4216EC` | ends a chain's column: looks up the group below its link (`0x476B89`, error 11 when it fails, as when a style 33 encloser is shorter than its row, which refuses the chart, or when a group with no link names no group), lays it out through the style table if it is stale (`0x421780`), sets its top level with the column's bottom and its stem over the parent box (styles 12 and 22), and adds its contour under the column's (`0x4377A6`) | [groups](../rendering/groups.md#the-column-routine), [stacks](../rendering/lists-and-stacks.md#style-33) |
| `0x4377A6` | adds one group's contour under another's, moved across; a side with no room folds the rest into its last step, the left side replacing that step's height (a slip) | [groups](../rendering/groups.md#slips-the-program-makes) |
| `0x4384A4` | whether a style ends in a link to the group below: 23 to 26, 28, 29, 32 and 33 | [groups](../rendering/groups.md#the-column-routine) |
| `0x522431` | `abs` | |
| `0x4209A2` | in the column routine: a stack group's stem, ⌊width/2⌋ less how far it reaches left of its origin | [stacks](../rendering/lists-and-stacks.md#exceptions) |
| `0x41ED1E` | in the column routine: adds the gap and half the line's pen to each box's left reach (`+0x18`) | [columns](../rendering/columns.md#how-far-a-column-reaches) |
| `0x4244D3` | sets a box's subtree reach (`+0x14` right, `+0x18` left) from its group's rectangle | [columns](../rendering/columns.md#how-far-a-column-reaches) |
| `0x41F0FB` | adds the box's *W* to its subtree reaches (`+0x14`, `+0x18`); for an encloser the left reach set at `0x4244EA` is its frame's left less its rectangle's, *W* outside it | [stacks](../rendering/lists-and-stacks.md#across-1) |
| `0x4407A1` | writes a level's width when an enclosing stack's box is widened by its enclosure; `0x44088E` passes it to the level above, and only then does `0x43F420` reach the top level | [box size](../rendering/box-size.md#stacked-boxes) |
| `0x436EB0` | a group's outline, a row at a time (args: group, rows, boxes to a row, bottom, floor, flags): beside each row but the last, down to the next row's top (`+0x34`); beside the last, its rectangles, then down to the group's bottom by its first box's reach (`+0x18`, `+0x14`) when that box's flag `+0xF5` bit 0 is set | [columns](../rendering/columns.md#packing-against-other-columns) |
| `0x437340` | in `0x436EB0` (called at `0x421492`), which merges a group's contour lists of (height, reach) and sets its rectangle (`+0x1c`, `+0x24`): writes each reach, the larger of a box's left reach and a floor from the column routine (`0x41EF96`); the last box counts its rectangle beside it | [columns](../rendering/columns.md#how-far-a-column-reaches) |
| `0x4383F0` | boxes per row for a style | [layout styles](../format/layout-styles.md) |
| `0x4358DA` | a subtree's clearance from the row so far: the largest sum of overlapping steps' reaches | [contours](../rendering/contours.md) |
| `0x4367DB` | starts a row's contour with its first subtree's, a step down | [contours](../rendering/contours.md) |
| `0x435A1E` | merges a subtree's contour into the row's | [contours](../rendering/contours.md) |
| `0x436768`, `0x435F7C`, `0x436D8E` | clears a contour; makes room for a step below the first; takes the first step off (clearing the left side's step by the right side's count) | [contours](../rendering/contours.md) |
| `0x4379C0` | a group's box entry by index, from the offsets at `+0xC4`; an entry is `0x208` bytes | [contours](../rendering/contours.md) |
| `0x423619` | the column line's position under a shaped box | columns |
| `0x421C7C` | whether a box shows text on a line below its frame on one side: walks its line records from the first at or below the frame's bottom, the even ones for side 1, the odd for side 0; no when the box's `+0xF4` has bit 4 | [lines outside the markers](../rendering/text.md#lines-outside-the-markers) |
| `0x424003` | in the row routine: starts a group's line below the parent's lines under its frame, when the flag a line beside its parent's side set earlier in the run is set and `0x421C7C` says so | lines outside the markers |
| `0x41DA68`, `0x41DB0C` | in the column routine: hand the row routine one box, and then the last row, of the group | lines outside the markers |
| `0x423612`, `0x42373C` | in the row routine: set the side passed to `0x421C7C`, 1 (left: styles 2, 5, 9) and 0 (right: 7, 16, 18), from the style switch at `0x423C4B` | lines outside the markers |
| `0x4D23C0` | pagination, across (second argument 0) or down (1): fits the chart to pages when `+0x2A` has flag 4, counts the pages and places the chart. Ported in `Pages` | [the page](../rendering/page.md#how-the-pages-are-settled), [fitting to pages](../rendering/page.md#fitting-to-pages) |
| `0x4D2F8C` | in pagination: centres the chart on its outline | [the page](../rendering/page.md#centred) |
| `0x41A77F` | reads the chart's outline from its block (offset `0x1C`) into the document (`+0x4E`, `+0x52`, the stem at `+0x76`), then paginates across and lays the title out | [the page](../rendering/page.md#how-the-pages-are-settled) |
| `0x4D440A` | paginates across and lays the title out a second time as the chart opens | [the page](../rendering/page.md#how-the-pages-are-settled) |
| `0x48BA35` | sets the pages' first span, 5000 each way, and 10 pages each way | [the page](../rendering/page.md#evidence) |
| `0x48C9D2` | reads `0x009B`: enabled into `+0x2A` flag 4, the scale into `+0x1F2`, the pages into `+0x3A` and `+0x26E` | [`0x009B`](../format/records/0x009b-fit-to-pages.md#reading) |
| `0x436BF7` | sets a group's rectangle (`+0x1C`) from its contour, the widest reach of each side (`SetRect` at `0x436D83`): a stack's frame, and at the root the chart's outline | [contours](../rendering/contours.md#the-outline), [the page](../rendering/page.md) |
| `0x4358C0` | a contour's right side, `0x40` + 8*d* bytes after its left | [contours](../rendering/contours.md) |
| `0x4D3558` | the title layout: the six parts' rectangles from the side widths, then the pagination down. Ported in `Pages` | [drawing](../rendering/drawing.md#the-other-parts) |
| `0x4D4060` | keeps each drawing shape 6 inside the margins on the span (`+0x7A`, `+0x7E`, `+0x56` − `+0x82`, `+0x5A` − `+0x86`) | [shapes](../rendering/shapes.md#kept-on-the-page) |
| `0x48C4A5` | on every open: sets the document's `+0x2A` to 3, so the chart frame is always printed | [the chart frame](../rendering/drawing.md#the-chart-frame) |
| `0x470629` | a title part's height at a width: lays its text out again unless it was laid out at that width less 8 | [drawing](../rendering/drawing.md#the-other-parts) |
| `0x4AC1DE` | draws one title part, through `0x4ABFC1`, from its rectangle's corner; its picture branch is never reached | [drawing](../rendering/drawing.md#printing-it) |
| `0x4AA598` | the page's background on screen: the page breaks, the margins and the dotted guides at each title side width | [`0x0020`](../format/records/0x0020-page-info.md#the-title-side-widths) |
| `0x4AAC0D` | the title painter: when printing, draws part 1 empty if its text is string 720, "Chart Title", in any case (`lstrcmpiA` at `0x4AADE0`) | [drawing](../rendering/drawing.md#the-title) |
| `0x421DB4` | the room a box's border takes beyond its outline for its lines: none for a hidden box (flag `0x04`), a silent position (`0x80`) or a box flagged `0x2000` | [hidden boxes](../rendering/drawing.md#hidden-boxes) |
| `0x41E25F` and 15 more in the column routine | a branch to a hidden box that has a group below it (`0x4385D2`): to its `+0x60` instead of its side, unclipped (`0x436918`) | [hidden boxes](../rendering/drawing.md#hidden-boxes) |
| `0x4243C5` | in the row routine: sets a group's stem start, except under a hidden parent | [hidden boxes](../rendering/drawing.md#hidden-boxes) |
| `0x41D067` | at the start of the column routine: lays out style 19 as 6 and internal 28 (file 33) as internal 33 (file 28) when the group has no parent group or its parent box is a silent position (`0x80`) | [layout styles](../format/layout-styles.md#styles-the-program-changes-as-it-lays-out) |
| `0x42301E` | in the row routine: a chain of assistants is style 24, or 32 by the manager's group style and place (table at `0x4230D6`) | [chains](../rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32) |
| `0x423193` | in the row routine: a chain below a silent position is laid out as style 25 | [layout styles](../format/layout-styles.md#styles-the-program-changes-as-it-lays-out) |
| `0x4356B6` | draws a stack's frame in pieces round its hidden boxes, with a line of pen 0 across each cut; not for listed stacks (`0x43562D`) | [hidden boxes](../rendering/drawing.md#hidden-boxes) |
| `0x421AAD`–`0x421C5A` | in the column routine: hand the row routine its runs, after the branches are set | [hidden boxes](../rendering/drawing.md#hidden-boxes) |
| `0x4AAED6` | builds the chart frame's rectangle: the margins on the span, inflated by the border's width (+ 1 across) and the shadow's room | [the chart frame](../rendering/drawing.md#the-chart-frame) |
| `0x44EFF8` | marks the sides of a box its own lines take | [connectors](../rendering/connectors.md) |
| `0x455322` | the connector handle routine | [`0x0055`](../format/records/0x0055-connector.md) |
| `0x448F0C` | the mouse's minimum size for a free line | [`0x0083`](../format/records/0x0083-shape.md) |

### Drawing

| Address | Routine | Page |
|---|---|---|
| `0x4CF20C` | draws the chart into a metafile | [rendering](../rendering/README.md) |
| `0x4AB1FA` | the page painter: the background, the title, the drawing shapes, then the chart's walks for the shadows (`0x5310A4`), for the second shadows (`0x5310A8`, when a painter set `0x5310B0`) and for the chart | [drawing](../rendering/drawing.md#order) |
| `0x4AB080` | paints the chart frame as a stand-in box, its shadow before the chart's walks and its border after them | [the chart frame](../rendering/drawing.md#the-chart-frame) |
| `0x431EDC` | the box painter, `DrawPosition`; a picture field at `0x432A9F` to `0x432BB0` | [drawing](../rendering/drawing.md#pictures-in-boxes) |
| `0x432FC5` | in the box painter: a line after a field (`02`), 2 right of its share or 1 left of where the line below leaves the box (`+0x60`) | [lines inside boxes](../rendering/drawing.md#lines-inside-boxes) |
| `0x432DB4`, `0x432F0A` | in the box painter: a line under a field (`03`), between the insets and to the border, at the field's entry's top (`+4`) and own height (`+0x10`); entries of 44 bytes at the box's `+0x158` | [lines inside boxes](../rendering/drawing.md#lines-inside-boxes) |
| `0x431B4F` | where a line across a box meets a rounded or octagonal shape at a height | [lines inside boxes](../rendering/drawing.md#lines-inside-boxes) |
| `0x43833A` | a box's room inside its border: the border's widths (`+0x70`, `+0x74`, `+0x78`) and the shadow's on each side (`+0x80` to `+0x8C`); kept by stacked and text-list boxes, which draw neither | [lines inside boxes](../rendering/drawing.md#lines-inside-boxes) |
| `0x423BBB`, `0x4236B0`, `0x4237E5` | in the row routine: where the line below leaves a box (`+0x60`), its middle, or a column's line for styles 2, 5, 9 and 7, 16, 18 | [lines inside boxes](../rendering/drawing.md#lines-inside-boxes) |
| `0x43170A` | the fill painter: a rounded box's corner from its rectangle before the border's inset, an octagon's from the inset rectangle (`0x42D642`) | drawing |
| `0x42ECD2` | the outline painter: the outer line and a double border's inner line, in the shape; both lines' patterns in the wider line's unit | [drawing](../rendering/drawing.md#shapes) |
| `0x42D75D`, `0x42DC14`, `0x42E3B4` | the outlines of a rectangle, a rounded rectangle (four arcs and four edges) and an octagon (a polygon, or for a pattern each cut solid and each edge patterned, after a piece between the corner and the offset `0x42ECD2` passes) | [drawing](../rendering/drawing.md#shapes) |
| `0x42D642` | an octagon's eight points, cut by the corner of its own rectangle | drawing |
| `0x42E965` | a rectangle less a pen's width: half on the left and top, the rest on the right and bottom | drawing |
| `0x42E9B3` | the inside of a box's shape for a line across it: within a double border's inner line or a single border's line, with that line's corner | [lines inside boxes](../rendering/drawing.md#lines-inside-boxes) |
| `0x4ABFC1` | a text object's lines: the first only, unless the text wraps; within a clip, the lines inside it | [text](../rendering/text.md#the-text-painter) |
| `0x4F3525` | draws a text's lines piece by piece, each line in up to three passes for its runs' shadows | [text](../rendering/text.md#the-text-painter) |
| `0x4F340A` | how many passes a line takes: 3 for a 3D shadow on one of its runs, 2 for a drop or block shadow, else 1 | [text](../rendering/text.md#the-text-painter) |
| `0x4F3110`, `0x4F2FF5`, `0x4F2E6B` | draws a piece of text: `TextOut` with no room, else `ExtTextOut` with each character's width less the overhang, half the overhang left | [text](../rendering/text.md#the-text-painter) |
| `0x430FA4` | a field's label and ": ", with the first run's font, colour and shadow | [text](../rendering/text.md#field-labels) |
| `0x4E7B63` | makes a run's two fonts through `0x4DEB14`: `+0x34` at its average width, `+0x38` at width 0 | [text](../rendering/text.md#the-text-painter) |
| `0x4E5808` | a shadow's step: (k + 1) × offset ÷ n, except a first step of an offset of 1 on a screen or printer, which is a device pixel (`LPtoDP`, then `DPtoLP` when that is under a pixel) | [drawing](../rendering/drawing.md#shadows) |
| `0x4E56ED` | a colour as the painters use it: when printing, `PALETTERGB` (the colour with `0x02000000`) | drawing |
| `0x42D580` | the corner of a shaped box: the smaller side times the shape's ratio (at most 0.4), made even upward. The row routine keeps a line beside a box clear of it | drawing, [groups](../rendering/groups.md#evidence) |
| `0x42F614` | the shadow painter: types 1–4 and 9 | drawing |
| `0x43006B` | the border painter, which also draws shadow types 5–8 | drawing |
| `0x435251`, `0x4345EE`, `0x433B56`, `0x433AEF` | draws a group's line segments, and a box's lines inside it, down to MoveToEx and LineTo, with the pen the DC holds; `0x433AEF` draws once each way when its last argument is set | [stacks](../rendering/lists-and-stacks.md#enclosed-stack-style-19), [lines inside boxes](../rendering/drawing.md#lines-inside-boxes) |
| `0x433DEB` | the segment painter: pulls a segment's ends in by its pen as its flags say | stacks |
| `0x42C754` | the line painter, with the dash patterns. Its last argument but one moves each end in by a unit; it takes a line whose x ends are equal as upright before it moves them | [connecting lines](../rendering/connecting-lines.md#line-patterns) |
| `0x458126` | the arrowhead | [connecting lines](../rendering/connecting-lines.md#arrowheads) |
| `0x44A49C`, `0x4CE1C1` | the `.WMF` reader and its caller; nothing uses them | [pictures](../format/pictures.md) |
| `0x461A24` | the `.BMP` importer; nothing uses it | [`0x0081`](../format/records/0x0081-0x0082-bitmap.md#the-order-of-the-chunks) |
| `0x44B05E` | Edit > Paste on the chart: pastes boxes in the program's own formats, or a picture with `0x46271C` | [pictures](../format/pictures.md#where-pictures-come-from) |
| `0x46271C` | pastes a picture shape from `CF_DIB`, else `CF_BITMAP` and `CF_PALETTE`; never `CF_METAFILEPICT` | [pictures](../format/pictures.md#where-pictures-come-from) |
| `0x4F61FC` | an Edit command (201–211) in a box's edit session; with no text control open it sends the command to `0x4F6170`, then `0x4CE5DA` | [pictures](../format/pictures.md#pasting-over-a-picture-in-a-box) |
| `0x4CE5DA` | the commands for a picture selected in a box's edit session: Edit > Copy (203), Paste (205) and Clear (211) | [pictures](../format/pictures.md#pasting-over-a-picture-in-a-box) |
| `0x4CDEF7` | reads a picture in a box from the clipboard: `CF_METAFILEPICT`, else `CF_DIB`, else `CF_BITMAP` and `CF_PALETTE` | [pictures](../format/pictures.md#pasting-over-a-picture-in-a-box) |
| `0x4CDD43` | reads `CF_METAFILEPICT`: the rectangle from its extents (× 144 ÷ 2540, 50 when 0 or less), then `CopyMetaFileA` and `GetMetaFileBitsEx` | [`0x0085`](../format/records/0x0085-picture-data.md#picture-kind) |
| `0x4620B0` | draws a metafile picture with `PlayMetaFile`; nothing while drawing into a metafile (`0x53367C`) | [shapes](../rendering/shapes.md#pictures) |
| `0x4622A3` | draws a packed bitmap with one `StretchDIBits`, its bits after a table of 2, 16 or 256 entries by the bit count | [shapes](../rendering/shapes.md#pictures) |
| `0x4623B9` | draws a picture of class `0x6D` (metafile, with `0x4620B0`) or `0x6E` (packed bitmap, with `0x4622A3`), loading it with `0x45CBCA` | [shapes](../rendering/shapes.md#pictures) |
| `0x45CBCA` | loads a picture's chunks from the store into one block | [shapes](../rendering/shapes.md#pictures) |
| `0x45D075` | paints a type 6 picture shape: clips to its outline on screen, then `0x46246D` over its rectangle less 4 | [shapes](../rendering/shapes.md#pictures) |
| `0x45CD20` | paints a type 8 picture shape: `0x4622A3` or `0x4620B0`, or `FillRect` when the picture can't be loaded | [shapes](../rendering/shapes.md#pictures) |
| `0x460080` | turns a bitmap and palette into a DIB with `GetDIBits`, in bands of about 20 000 bytes from the top | [`0x0081`](../format/records/0x0081-0x0082-bitmap.md#a-pasted-bitmap) |
| `0x44D989` | takes `CF_PALETTE` and turns a bitmap into a DIB with `0x460080` | pictures |
| `0x46246D` | draws a bitmap picture, one `StretchDIBits` per chunk from the top, each as tall as its share of the rows, setting the shared header's `biHeight` to each chunk's rows | [`0x0081`](../format/records/0x0081-0x0082-bitmap.md#the-order-of-the-chunks) |

### Calculation

| Address | Routine | Page |
|---|---|---|
| `0x50763A` | recalculation: one tree walker per formula scope. **Disabled**: it clears its output, sets its result to 0 and jumps to its exit. | [`0x0013`](../format/records/0x0013-formula.md) |
| `0x502CA8` | the formula accumulator | `0x0013` |
| `0x4FD98A` | the property getter | [below](#the-property-interface) |
| `0x4FE0B8` | the property setter | below |
| `0x4E43FC`, `0x4E443E` | the two flag helpers, which turn a value into a bit with a branch | |

### Editing

| Address | Routine | Page |
|---|---|---|
| `0x4140DD` | a box tool's click: works out where the box goes, then sizes, lays out and paginates (`0x43F494`, `0x4375BE`, `0x41A77F`) | [editing](../editing.md#the-box-tools) |
| `0x41179E` | makes a tool's box: copies the clicked box (`0x4115D4`), makes a group (`0x42662E`) or an entry (`0x42613C`, `0x426DD1`), hangs it (`0x4281FA`) | [editing](../editing.md#the-box-tools) |
| `0x4381F6` | marks a group and the groups above it stale, and the entries they hang from as having boxes below to measure | [editing](../editing.md#laying-out-after-an-edit) |
| `0x40D3EA` | Edit > Clear (211): takes the selected boxes out with `0x40C548`, joins groups with `0x408ED3`, sets the levels again (`0x427FCA`) and measures every box | [editing](../editing.md#deleting-boxes) |
| `0x4AEB3A` | empties the texts of the last box when Clear would take every box | [editing](../editing.md#deleting-boxes) |
| `0x4C8E27` | typing into a selected box: opens its text for editing on the first character, which `0x49E2D9` passes on | [editing](../editing.md#typing-a-boxs-text) |
| `0x48141B`, `0x4811B3` | the end of the typing: refuses a chart over 22 by 17 inches (string 21, `0x4AE776`) and puts the text back | [editing](../editing.md#typing-a-boxs-text) |
| `0x41B63B` | the Styles menu: walks the groups (`0x401000`) with a callback; styles nothing, it sets the default with `0x41C995` | [editing](../editing.md#group-styles) |
| `0x4C1620` | builds the menus' pictures at startup; disables Styles commands 307, 310, 311, 317, 320, 321 and 331 | [editing](../editing.md#group-styles) |
| `0x41CA83` | refuses a style under 23 or co-managers for an assistant (message `0x1C`) | [editing](../editing.md#group-styles) |
| `0x401000` | the Styles menu's walk: a group's callback runs after the groups below it, and sums their counts of selected boxes and lines into `+0x44` and `+0x48` | [editing](../editing.md#group-styles) |
| `0x401D24` | `_PGGroup`: a group style on a group, or on the groups below the silent positions of a group whose silent positions may stand anywhere (`0x4173B8`, `0x417636`); returns at once for a group below such a silent position, and never styles the group with them | [editing](../editing.md#group-styles) |
| `0x4173B8` | gathers the selected boxes of the groups below a group's silent positions into one group, below one silent position | [editing](../editing.md#group-styles) |
| `0x40578C` | `_PGAsst`: the assistants' styles (325, 331); makes a group of assistants with `0x417E0C` | [editing](../editing.md#group-styles) |
| `0x405C9F` | `_PGSetBranchID`: sets a group's style, its lines and the box above, and clears each entry's `+0x58` and `+0x5C`; refuses co-managers (`0x6E`) when a box's branch is hidden | [editing](../editing.md#group-styles) |
| `0x4DA77C` | sets the alignment of every field of a box's text | [editing](../editing.md#group-styles) |
| `0x43A4CA` | `CHF_SelMsgL`: selects or deselects a group's lines; message `0x452` (Select > Group) selects them all | [editing](../editing.md#group-styles) |
| `0x4194DC` | makes co-managers: a silent position last (group `+0x90` counts the silent positions at the end), and the groups below gathered below it (`0x419774`) | [editing](../editing.md#co-managers) |
| `0x417C0F` | takes each run of a group's entries that are selected, or that aren't, out of the group with `0x4294D2` | [editing](../editing.md#group-styles) |
| `0x417636` | splits a group's entries into up to three copies, each below a silent position of the group, which then has silent positions anywhere | [editing](../editing.md#co-managers) |
| `0x4289B6` | adds a silent position with a group below it | [editing](../editing.md#co-managers), [paste](../editing.md#copy-cut-and-paste) |
| `0x43ABCA` | `CHF_SelPos`: a press on a box; selects it, or for a selected box marks it for text editing or lets it move | [editing](../editing.md#selecting) |
| `0x43B28B` | `CHF_SelLine`: selects the lines under a selection rectangle | [editing](../editing.md#selecting) |
| `0x4A5E36` | the selection tool's button release: ends a drag and calls `0x415177` | [editing](../editing.md#moving-a-box) |
| `0x415177` | moves a box: within its group with `0x428CFF`, otherwise out with `0x4294D2` and in with `0x426DD1` or as a new group with `0x4281FA` | [editing](../editing.md#moving-a-box) |
| `0x43B844` | `CHF_InvPos`: the drop zone under the mouse (11 before, 12 after, 13 and 14 in a column, 18 below) | [editing](../editing.md#moving-a-box) |
| `0x429FB8` | marks the shared sizes a group set to be worked out again | [editing](../editing.md#moving-a-box) |
| `0x40A649` | Edit > Copy (203) and the copy Cut (202) makes: with every box selected, Copy copies the whole document (`0x40A4FD`), and otherwise the selection (`0x409C2B`) | [editing](../editing.md#copy-cut-and-paste) |
| `0x40FD93` | Edit > Paste (205) on a box: fills a box that shows nothing with the one box copied, and otherwise makes the copied groups (`0x40F279`) and joins them to the group below the box (`0x42932D`, `0x427FCA`, `0x4191F5`, `0x4281FA`) | [editing](../editing.md#copy-cut-and-paste) |
| `0x40F279` | makes a paste's groups, each with the copied group's style, lines and gaps, and its boxes with their copied sizes | [editing](../editing.md#copy-cut-and-paste) |
| `0x40EE23` | gives a pasted box its connector slots (`+0xC4`) and copies their connectors; marks the box to be measured (flag 2) | [editing](../editing.md#copy-cut-and-paste) |
| `0x418BFB` | joins two groups; with its fifth argument (a paste's, through `0x4191F5` and `0x4190CC`) it keeps a group's silent positions that may stand anywhere by adding one with `0x4289B6` | [editing](../editing.md#copy-cut-and-paste) |
| `0x4291AF` | takes a group's boxes, and the groups below them, out of their levels' shared sizes | [box size](../rendering/box-size.md#shared-sizes) |
| `0x4F4910`, `0x4DF081` | Text > Font (401): fills the Font dialog with what the selected text has in common, then sets what it returns | [editing](../editing.md#text-styles) |
| `0x404CFF` | `_PGSetLine`: a Lines command on a group's selected segments: thickness (`+0xA8`), None (flag `0x800`) or pattern | [editing](../editing.md#line-styles) |
| `0x405340` | `_PGSetLineColor`: sets a group's line colour (`+0xAC`) when any of its segments is selected | [editing](../editing.md#line-styles) |
| `0x43DB0F` | Select > Connecting Lines (1109, message `0x455`): selects every group's segments and no box | [editing](../editing.md#line-styles) |
| `0x468EC0` | notes that the chart has a colour palette (`0x531670`), so the save writes every text run's and line's colour | [editing](../editing.md#colour-palettes) |
| `0x4A57DC` | a drawing tool's button press: starts the drag, or for the connector tool takes the box and side | [editing](../editing.md#drawing-tools) |
| `0x4A42B7` | keeps a drawing tool's drag inside the page's margins, scrolling the window | [editing](../editing.md#drawing-tools) |
| `0x4A74B9` | the text tool's click: opens a text control at the point, or edits the box or title clicked | [editing](../editing.md#text-boxes) |
| `0x47B10A`, `0x47BC30` | measure a text box's lines and make the text box when its typing ends | [editing](../editing.md#text-boxes) |
| `0x446EFF`, `0x447452` | a box's four connector slots: gives a connector's end a free slot, or refuses it | [editing](../editing.md#connectors) |
| `0x44F1E4` | paints the connectors, routing each first with the boxes' rectangles inset by their line room | [connectors](../rendering/connectors.md#routing-sets-the-offsets) |
| `0x44FFA1` | routes a connector: fills unset offsets with a stub and sets the turn for facing or apart boxes | [connectors](../rendering/connectors.md#routing-sets-the-offsets) |
| `0x453D28` | after an edit's layout, updates each connector's box rectangles one end at a time, routing after each, and keeps it on the pages | [connectors](../rendering/connectors.md#routing-after-an-edit) |
| `0x406917` | a Boxes or Lines command: calls a `_PGSet*` routine on each group through `0x401000`, then lays the chart out | [box styles](../editing.md#box-styles) |
| `0x40179D` | `_PGSetBorder`: a border style on the selected boxes, or on a stack's frame | [box styles](../editing.md#box-styles) |
| `0x40142C` | `_PGSetShadow`: a shadow on the selected boxes, or on a stack's frame | [box styles](../editing.md#box-styles) |
| `0x405523` | `_PGSetBorderColor`: a border colour, which also gives a borderless box or a frame a single line | [box styles](../editing.md#box-styles) |
| `0x43ED30` | sets one entry's border widths, pen, shadow and borderless flag, and changes its size by the change in its room | [box styles](../editing.md#box-styles) |
| `0x41A98D` | starts the status bar's progress meter for a layout (string 1003) | [box styles](../editing.md#box-styles) |
| `0x4534E0` | cuts the offset of a connector segment that runs past the pages' margins | [connectors](../rendering/connectors.md#kept-on-the-pages) |
| `0x46BC34` | writes the connectors: each one's record, then its line and line shadow where they differ from the defaults, its selection and its arrowheads | [editing](../editing.md#connectors) |

## Exported functions

The names give the original terminology. Those the other pages rely on:

| Export | Does |
|---|---|
| `OEMOpenChart`, `OEMSaveChart` | open and save a chart. `OEMOpenChart` picks its reader by the file's extension. |
| `CHBHorizHandler`, `CHBColumnHandler` | the two layout routines |
| `DrawPosition` | the box painter |
| `DP_AnglHandler` | the angled-line (connector) tool |
| `OPACountFn` | converts Org Plus Advanced head-count codes |
| `CHF_SetSelPos` | one of the selection routines |
| `_PGSetBranchID` | sets a group's style, resetting its stored positions and its boxes' extra space |
| `_PGSetSpace` | sets a group's spacing. No callers inside the program. |
| `_PGSetShape` | sets a box's shape |
| `_PGSetBorderPat` | sets a border's line style, the "border pattern"; a borderless box gets a single line |
| `_PGSetArrow` | sets an arrowhead |
| `_PGShowPos`, `_PGShowBr` | Hide and Show Box; Hide and Show Branch |
| `_PGShowPic` | makes a box show a picture |
| `_PGTextAtt` | sets text attributes: wrapping, name format |

Every `_PG` command that acts on the selection tests property `0x79`.

## Flags

### Document flags

| Flag | Meaning | Stored at |
|---|---|---|
| `0x00020000` | centre the chart horizontally | [`0x0022`](../format/records/0x0022-page-setup.md) offset 10 |
| `0x00040000` | centre the chart vertically | `0x0022` offset 8 |
| `0x00100000` | ❓ | [`0x0FFD`](../format/records/0x0ffd-global-info.md) offset 6 |
| `0x02000000` | hide branch markers | `0x0FFD` offset 2, inverted |
| `0x04000000` | hide page breaks | `0x0FFD` offset 4, inverted |
| `0x08000000` | recalculate automatically | [`0x0098`](../format/records/0x0098-recalculation.md), inverted |

### Box flags

| Flag | Meaning | Stored at |
|---|---|---|
| `0x01` | shares width | [`0x0051`](../format/records/0x0051-box.md) offset 10 |
| `0x02` | shares height | `0x0051` offset 12 |
| `0x04` | hidden | `0x0051` offset 6 |
| `0x10` | hidden branch | `0x0051` offset 8 |
| `0x80` | silent position | box type 4 |
| `0x200` | excluded from calculations | `0x0051` offset 18, [`0x009A`](../format/records/0x009a-exclude-from-calculations.md) |
| `0x800` | amounts not counted | `0x0051` offset 14 |

### Other flags

| Where | Flag | Meaning |
|---|---|---|
| group | `0x20` | silent positions allowed anywhere ([`0x0041`](../format/records/0x0041-group.md) offset 14) |
| group | `0x40` | [`0x0041`](../format/records/0x0041-group.md) offset 15; ignored on read |
| field | `0x01` | the text isn't a valid number |
| field | `0x02` | the amount counts in calculations |
| field | `0x20` | the field has a formula |
| text | `0x02` | wrap |
| text | `0x400`, `0x800` | a head-count code without, and with, the manager |
| text | `0x1000` | show the field's label |
| text | `0x4000` | a name format is set |
| line | `0x08`, `0x10` | an arrowhead at end 0, at end 1 |
| shape | `0x04` | which diagonal a free line is; allow distortion for a picture |
| template field entry | `0x01` | hidden |
| number format | `0x01`, `0x10` | currency; an explicit digit count |
| global `0x53367C` | set | the chart is being drawn into a metafile: the painters select runs' second fonts and take no device pixel for a shadow's step |

## Object classes

The program keeps its objects in a store (a paged file in `C:\TEMP`), each identified by a class and an id.

| Class | Object |
|---|---|
| `0x65` | a group |
| `0x67` | a label setup (box template) |
| `0x68` | a box template without its picture fields, for a box marked by `0x0087` |
| `0x6A`, `0x6C` | a picture stored as a bitmap with a palette |
| `0x6D`, `0x6E` | a picture stored as plain data: kinds 1 and 0 |
| `0x6F` | a preserved object, written back as `0x1000 + n`; in Org Plus for Windows 3.0, object 0 is the formulas' calculation order |

Internal object types of the drawing list are the [shape types](../format/records/0x0083-shape.md#shape-type); a connector is type 7. Field objects of internal type 1 are pictures and type 2 amounts.

## The property interface

The formula, sort and navigation code reads boxes, fields and the document through numbered properties, not directly. A getter answers these ids, and a setter changes only `0x6C` and `0x6D`. Each of the getter's 50 or so callers passes a constant id.

| Id | Of | Value | Callers |
|---|---|---|---|
| `0x66` | box | whether the box is the document's current box | sort, formula walkers |
| `0x6C` | field | field flag `0x02`: the amount counts in calculations | the formula accumulator; set by the exclude-amounts dialog |
| `0x6D` | box | 1 unless box flag `0x200` (excluded from calculations) is set | the formula accumulator; set by the exclude-amounts dialog |
| `0x71` | box | its number of subordinates (answered elsewhere) | the formula walkers |
| `0x72` | box, *n* | its *n*th subordinate (answered elsewhere) | the formula walkers |
| `0x73` | box | whether the box shows a picture (template class `0x68`) | none |
| `0x74` | document | document flag `0x00100000` | none |
| `0x76` | box, field *n* | whether the box's template places field *n* | formula code |
| `0x77` | box, field *n* | whether the box's template places field *n* and doesn't hide it | none |
| `0x79` | box | whether the box is selected | sort, navigation |
| `0x7A` | box | box flag `0x04`: a hidden position, which the formula walkers skip | formula walkers |
| `0x7C` | field | whether the field has a formula: an internal field flag and a formula slot from 1 to 28 | formula code |
| `0x80` | field | field flag `0x01`: the text isn't a valid number | formula code |

No caller in this build asks for `0x73` or `0x74`. So the only code that reads [`0x0FFD`](../format/records/0x0ffd-global-info.md) offset 6 never runs.

## Commands

Menu command ids, as `UI.command` in the harness takes them. `ui.commands()` lists every item with its state.

| Id | Command |
|---|---|
| 205 | Edit > Paste |
| 302, 304, 308, 309 | Org Plus styles not on the menu: file codes 1, 9, 8 and 7 |
| 340, 350 | style 0 with stem position 1, 2 |
| 342, 352 | style 1 with stem position 1, 2 |
| 804 | Help > Chart Info |
| 1101 | Edit > Select > All |
| 1500–1599 | border pen codes ([border style](../format/records/0x0053-border.md#how-the-value-is-worked-out)) |
| `0x641`–`0x648` (1601–1608) | Boxes > Shadow, items 1–8 |
| `0x6A4` + *n* | Lines > Thickness of *n*, for *n* up to 99 |
| 3001–3012 | the palette's tool buttons |

None of the 4,803 menu command ids sets the [stored-but-unused values](open-questions.md#values-the-program-stores-but-never-uses).

## Resources

| Resource | Holds |
|---|---|
| strings `0x5DD`–`0x5EF` | the reader's error messages |
| strings `0x5DD`–`0x60E` | the loader's verdicts: the id is the loader's return value |
| strings `0x60F`–`0x615` | the banner text |
| strings `0x2CEC`–`0x2CFC` | the conversion messages |
| dialog `PICTSIZE` | Picture Sizing |
| dialog `PASTEDLG`, control `OPWPASTELIST` | the text importer's column matching, headed "Drag data up to match:" (control 203) |
| strings `0x228`, `0x229` | the text importer's question about a record with another number of fields |
| dialog `CHARTINFO` | Help > Chart Info |
| dialog `IDD_EXCLAMOUNTS` | exclude amounts. Its template doesn't survive in this build. |

The build carries Org Plus's calculation code but no interface text for it: the string resources its formula code would load don't exist. It reads `OrgPlus.ini`, section `[AMOUNTEDIT]`.

## OrgPlus 4 and OrgPlus 5

HumanConcepts' programs, read from their installers (`orgharness.orgplus45`) but never run. Their routines, by the address in their own files:

```bash
cd Harness && .venv/bin/python -c "from orgharness import orgplus45; print(orgplus45.path(5, 'HCOpx5.dll'))"
```

| File | Address | What |
|---|---|---|
| OrgPlus 4 `Opw32.exe` | `0x47A1F0` | writes a link's `0x009E` and `0x009D`, nothing for a length of −1 ([link](../format/records/0x009d-0x009e-link.md)) |
| | `0x47ADF2` | the canvas writer |
| | `0x47AE9F` | writes preserved objects as `0x2000 + n` ([preserved](../format/records/0x1000-preserved.md)) |
| | `0x47B374` | writes the chart's `0x00A2` |
| | `0x47D061`, `0x47D1F0` | write a shape's `0x00A1` |
| | `0x47DE56` | writes a box's `0x00A1` |
| | `0x47E56C` | the box text writer |
| | `0x480E54` | the backgrounds writer: `0x4016`, and `0x4020` with `0x00A4` and `0x00A3` for each entry of the table at `[0x563588]` ([backgrounds](../format/records/0x4016-backgrounds.md)) |
| | `0x4A184E` | reads preserved records `0x2000`–`0x23E7` |
| OrgPlus 4 `Common.dll` | `0x10001530`, `0x10004F20` | draws a background |
| | `0x10005E20` | `IsTransparent` |
| | `0x10006270` | writes a background's image, converted to JPEG |
| | `0x10006510` | the `CArchive` writer of a background |
| | `0x10006920` | `BGSCache_PersistMem` |
| OrgPlus 5 `HCOpx5.dll` 5.0.137 | `0x1010BB10`, `0x1010C8C0` | write and read a packed integer of the [property stream](../format/property-stream.md) |
| | `0x1010CF60`, `0x1010D5E0` | read and write a property |
| | `0x1010AE70` | checks the document's format version |
| | `0x1010E390` | `OV5::CWriter`: writes the document's header |
| | `0x1011B920` | writes a record: id, data, length |
| | `0x1011C960` | `OPX::CWriter` begin: the signature |
| | `0x1011C9F0` | writes the embedded document: saves, compresses, encrypts with a password, writes `0x00AA` chunks |
| | `0x1011CCD0` | `OPX::CWriter` end: the [writer note](../format/records/0x0d0b-writer-note.md) and the footer |
| | `0x100F95B0` | the project's header: the values of [`0x0004`](../format/records/0x0004-document-header.md) |
| | `0x10124932`, `0x10124A2A` | read the reports' data and length |
| | `0x10131350`, `0x101436D3` | add the version to the writer note |
| | `0x10141EDA` | writes the [reports](../format/records/0x4022-reports.md) section |
| OrgPlus 5 `OrgPlus5.exe` | `0x405D00` | the General page of the Properties dialog |
| | `0x404960`, `0x407FE0` | the Summary page: its controls, and the chart style's properties they show |
| | `0x471600`, `0x47918A` | the time now; sets it as the last refresh |
| OrgPlus 5 `OPViewCtrl.dll` | `0x10049DD0`, `0x1004B4E0` | `CChartAppImpl::ConvertReports`: write and read the [reports](../format/records/0x4022-reports.md) |
| OrgPlus 5 `HCOpml.dll` | `0x10013B10` | the names of the branch styles in OrgPlus's XML |
| OrgPlus 5 `OP5Wizard.dll` | `0x100ADD70`, `0x100AE290` | `GetRefreshUniqueFieldId`, `GetRefreshableHierarchy` |
| | `0x1002FF00` | finishes an import |
| OrgPlus 5 `OPDatabase.dll` | `0x100046D0` | `CDbPidMgr::WriteRefresh`: saves an import's settings |

The classes in `HCOpx5.dll` are named by their run-time type information: `OV5::CReader`, `OV5::CWriter` (vtable `0x101685A0`), `OPX::CReader`, `OPX::CWriter` (`0x10168AC0`) and `CUocfBackground`, which reads OrgPlus 4's backgrounds.

## Org Plus for Windows 3.0

`OPW.EXE`, "Version 3.00, December 16, 1994", is a 16-bit (NE) program, so the harness reads its code rather than running it. Addresses are *segment*:*offset*, with segments numbered from 1 as the NE header lists them; segment 26 is the data segment (`DS`).

```bash
cd Harness && .venv/bin/python -m orgharness.orgplus3 --disasm 24:199E -n 80
```

```bash
cd Harness && .venv/bin/python -m orgharness.orgplus3 --callers 24:0974
```

`orgharness.orgplus3.program()` gives the parsed executable: its 26 segments, relocations, 174 named entry points and the ordinals of its imports from KERNEL, USER, GDI, COMMDLG, OLESVR, SHELL, KEYBOARD and WIN87EM. `1:02F4` is the compiler's stack check, called first by most routines.

| | |
|---|---|
| File | `OPW.EXE` |
| Segments | 25 code, 1 data |
| Imports | 12 modules, among them `OPWFEN`, `IMAGEMAN`, `IMGX`, `CTL3DV2` and `OLESVR` |
| Exports | 174, including `OEMOPENCHART` (`16:4880`), `OEMSAVECHART` (`16:5EEE`), `OLES_GETDATA` (`18:97EE`), `OLES_SETDATA` (`18:9A4E`) and `OPACOUNTFN` (`12:CEC4`) |

### The object store

The chart lives in a store of objects keyed by class and id ([the `.OPW` format](../format/opw.md)). Arguments are (store, class, id, …).

| Address | Routine |
|---|---|
| `10:6C36` | get an object's memory block |
| `10:5424` | put an object; its size includes the 16-byte block header |
| `10:5332` | delete every object of a class |
| `10:AE98`, `10:AFAA` | count a class's objects; the id of the *n*th |
| `10:7E70` | create a store |
| `10:7F26` → `10:793C` | open a store: reads and checks the 202-byte header |
| `10:7F68` | flush a store |
| `10:98FE`, `10:9B84` | free a block; copy one |

### Opening and saving

| Address | Routine | Page |
|---|---|---|
| `16:446A` | the reader for an extension | [`.OPW`](../format/opw.md) |
| `16:329E` | open a document: a new store for OPX, the file itself for `.OPW` | [`.OPW`](../format/opw.md) |
| `16:1A4C` | read OPX into a store | |
| `16:0E5C` | load the document from its store, upgrading its version to 5 | [`.OPW`](../format/opw.md) |
| `12:1108` | the OPX reader's top-level loop | |
| `12:0FC2` | read a preserved record back into a class `0x6F` object | [`0x1000`](../format/records/0x1000-preserved.md) |
| `12:D2F2` | the print-time-code conversion | [`0x0FFC`](../format/records/0x0ffc-print-time-code.md) |
| `9:5100` | save as OPX | |
| `9:5545` | write the version records: writer id 2 | [`0x0002`](../format/records/0x0002-0x0003-version.md) |
| `9:5E92` | write the preserved records | [`0x1000`](../format/records/0x1000-preserved.md) |
| `9:AAB0` | write a record | |
| `18:7062` | the OLE native data: a `u32` length and the chart as OPX | [embedding](../format/embedding.md#microsoft-organization-chart-10) |
| `18:6D2A` | take native data: OPX if bytes 4–7 are `UOCF`, else a store (`16:7CB0`) | [embedding](../format/embedding.md#microsoft-organization-chart-10) |

### Calculation

| Address | Routine | Page |
|---|---|---|
| `24:0974`, `24:0A52` | lock and unlock the calculation order (class `0x6F` object 0) | [`0x1000`](../format/records/0x1000-preserved.md) |
| `24:0A78` | reset the calculation order | [`0x1000`](../format/records/0x1000-preserved.md) |
| `25:A8C2` | work out the calculation order; `25:AB50` reports a circular reference | [`0x1000`](../format/records/0x1000-preserved.md) |
| `24:644E` | recalculate, if there is an order | [`0x0013`](../format/records/0x0013-formula.md) |
| `24:6F98` | work out one field, by scope (jump table `24:7542`) | [`0x0013`](../format/records/0x0013-formula.md) |
| `24:199E` | the accumulator (jump table `24:1C2C`, by function − 1) | [`0x0013`](../format/records/0x0013-formula.md) |
| `24:21E0` | reset an accumulator | |
| `24:5E08` | compose a formula string | [`0x0013`](../format/records/0x0013-formula.md) |
| `24:50B0` | build a `0x0013` record | [`0x0013`](../format/records/0x0013-formula.md) |
| `23:0098` | an amount field's 22-byte formula settings: function, scope, flags, source field | |
| `23:E192` | the Formula dialog | [`0x0013`](../format/records/0x0013-formula.md) |

### Resources

| Resource | Holds |
|---|---|
| strings 9001–9010 | the functions' names |
| strings 9016–9026 | the scopes' names |
| string 9041 | the circular-reference message |
| strings 1560, 1561 | "CntBrnMgr", "CntBrnNoMgr", the head-count fields' labels |
| string 131 | the print-time-code message |
| string 2036 | the Open dialog's filter, "Organization Chart (OPX) (*.OPX;*.OPW)" |
