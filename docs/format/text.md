# Text files

The program imports a text file when its extension is `TXT` or `TAB` ([older formats](versions.md#older-formats)). Each line is a box. The user says whether each record names its manager, and if so which columns make the employee's name and which the manager's. Everything here is about the 1995 build. The samples in `Samples/Generated/TextImport` were imported by the program, which saved each one beside it as `.opx`. The `.json` beside each file gives the columns it was matched with.

| | |
|---|---|
| Extensions | `TXT` (commas separate fields), `TAB` (tabs separate fields) |
| Text | the ANSI code page (1252), unconverted |
| Records | at most 2000 ([limits](#the-programs-limits)) |
| Fields read | 30 a record, at most 3000 bytes a record |
| C# | `OrgPlusText`, `OrgPlusTextImport` |
| Samples | `Samples/Generated/TextImport/*.txt`, `*.tab`, with the chart the program made of each |

## Layout

A **record** is everything up to a carriage return (CR, `0D`).

- A line feed (`0A`) is dropped wherever it is, so CR LF, LF CR and CR all end a record.
- Text after the last CR is not a record.
- A file with no CR has no records. The program refuses it with "Unable to open file. It has no data records."

A record's **fields** are split at the separator: a comma in a `TXT` file, a tab in a `TAB` file.

- **Quotes**, in a `TXT` file only, turn quoting on and off. While quoting is on, a comma is text. The quote itself is dropped, so `"a""b"` is `ab`. A quote left open takes in the rest of the record, and quoting ends with the record. In a `TAB` file quotes are text.
- **A NUL** ends its field's text. The bytes after it, up to the separator, are dropped but still count towards the record's [3000 bytes](#the-3000-bytes).
- **Spaces** are kept, leading and trailing.

```
"Smith, John",President,,      → Smith, John | President | (empty) | (empty)
Ann,"VP, Sales",,John Smith    → Ann | VP, Sales | (empty) | John Smith
```

### The number of fields

The first record's fields, one more than its separators, are the file's number of fields. A record with another number stops the import there: only the records before it are imported.

When a later record has the first record's number again, the program asks first, with Yes and No:

> Each record must contain the same number of fields before you can import into MS Organization Chart. Record *N* of this file has a different number of fields.
> Do you want to import all records before this one?

*N* counts from 1. Answered No, the program imports nothing. When no later record has the first record's number again, the program doesn't ask and imports the records before the different one.

### The 3000 bytes

A record keeps at most 3000 bytes. Each field counts its bytes, NULs and the bytes after them included, quotes and line feeds not, and one more for its end. A field is kept when the count up to and including its end is at most 3000. When a byte of a field's text brings the count to 3000, that field is lost too; when a field's end does, only the fields after it are. A lost field is missing from the record, which is not the same as empty ([composing](#the-fields)).

### Columns

The importer reads the first 30 fields of a record. The 31st is ignored. A file whose records have 32 or more fields crashes the program: the 32nd field's offset overwrites the pointer to the record, and the next read faults. The program catches no such fault, so Windows reports an application error and the program ends, losing any unsaved chart ([evidence](#evidence)). A file of 31 fields crashes it too when the user matches the manager's name and not the employee's: the manager's columns are then taken for a 31st field, which overwrites where the routine returns to. A reader should read the first 30 fields of such a file as of any other.

## Matching columns

After reading the file the program asks "Does each text record contain the name of its manager?" with Yes, No and Cancel. Cancel imports nothing.

**Yes** shows the dialog `PASTEDLG`, headed "Drag data up to match:". Its list has a slot for the manager's name, then the employee's name, then the first record's fields, one slot each. The user drags fields up into the two name slots, in order. A field dropped onto another slot's first item goes before that item. A slot that drag empties is removed, so the fields left below keep their order. The columns in the employee's slot make the **employee's name**, those in the manager's slot the **manager's name**. The list captures the mouse while its button is down, so a drag released outside it still drops: above the list, into the top slot, the manager's. While the mouse is above or below the list, the list scrolls towards it, at most 16 pixels at a time, until the mouse moves again.

The list shows the two name slots and five fields; it has scroll bars for the rest. A field further down is matched by scrolling to it with the scroll bar, then dragging it above the list, which scrolls back up, and down onto the slot.

**No** imports with neither. So does Yes with only one of the two matched: the [tree](#the-tree) has no names. The [fields](#the-fields) still follow the matching.

## The fields

Field *r* is column *r*, for each column below 30 and below the file's number of fields, except:

- the employee's columns make one field, numbered as the first of them, whose text is all of theirs. The other employee columns make no field;
- when the records name their managers (both slots matched), the manager's columns make no field. Otherwise they are fields with no text.

A field's text in a record is its columns' texts in order. Each column after the first adds a space before it, unless it is a column the record lost, which adds nothing. Text past 3000 characters is cut, and an empty result is no text. A single space is text.

Then the program converts the chart as it does every import ([versions](versions.md#the-four-fields-kept)). The fields kept are the **first four** of these, by number. When there are fewer than four, new fields are added, numbered with the lowest numbers not taken. A field kept counts even if no box has text in it. They keep their places by number and are named Name, Title, Comment 1 and Comment 2 in the order they were picked.

```
Ann,,Boss,x        employee [0], manager [1]
fields 0, 2, 3 and a new field 1 → Name = 0, Title = 2, Comment 1 = 3, Comment 2 = 1;
in the list by number: Name, Comment 2, Title, Comment 1
```

Each box shows the kept fields it has text in. Its template is the set of those fields, as a bit mask in pick order, or template 1 when it has none.

## The tree

### With names

A **name** is the composed text of the employee's or manager's columns, as [above](#the-fields), cut to 30 characters. Names are compared with `lstrcmpiA`, which is Windows' word sort ignoring case: two names are the same when their sort keys are ([evidence](#evidence)). In code page 1252, under the default sorting table:

- case doesn't count in any letter: `é` is `É`, `š` is `Š`, `ÿ` is `Ÿ`, `œ` is `Œ`;
- `Æ` and `æ` are `AE`, `ß` is `ss`, `Þ` and `þ` are `TH`, `Œ` and `œ` are `OE`;
- accents count: `é` is not `e`, `ð` is not `d`, `ª` is not `a`;
- so does a superscript: `Jo²` is not `JO2`;
- hyphens, apostrophes, the soft hyphen and control characters count, though after the letters: `Anne-Marie` is not `AnneMarie`. So do spaces.

A locale with its own sorting table may compare differently.

1. **Groups.** Each record, in file order, joins the first group made for its manager's name that has fewer than 100 boxes, or makes a new one. An empty manager's name is a name like any other.
2. **Managers.** The groups are taken in the order they were made, and their boxes in order. Each box takes, as its subordinates, the first group made for its employee's name that isn't placed yet. A duplicate name's later boxes take the later groups of that name, if any.
3. **The top** is the first group, in the order made, that is not placed.
4. **The rest.** Each other group not placed goes below the first box with no subordinates. The search takes the groups in the order they were made, including groups not yet placed, and their boxes in order. The second group of a manager with 101 subordinates goes in this way, and so does a group whose manager no record names.
5. **Loops.** If any group cannot be reached from the top, the program refuses the file with a message that has no text of its own: "\nPress F1 for Help." Three cases do this: a box that is its own manager, two boxes that are each other's manager, and a group whose first box with no subordinates is one of its own boxes or below them.

```
t,Ann,Z         employee [1], manager [2]
u,Bob,Ann       groups made: 1 "Z" (t), 2 "Ann" (u, v), 3 "" (w)
v,Cy,Ann        Ann takes group 2; Z takes group 1; group 3 is the top
w,Z,            → 3: w (Z) ─ 1: t (Ann) ─ 2: u, v
```

### Without names

The first group takes one box and every other group ten, in file order. Each group goes below the first box with no subordinates, so the chart fills a level at a time.

### Styles

A group's layout style goes by its depth: a row at depths 0 and 1, pairs (style 3) at depth 2, a column (style 2) deeper.

## The chart

What the program saves after the import and the conversion:

- **Groups** are numbered in the order they were made. The top group's number is in [`0x0024`](records/0x0024-root-group.md) and in [`0x0FFD`](records/0x0ffd-global-info.md) offset 20, the current box. Groups are written depth first, and the groups below a group's boxes follow it in the order of those boxes. Boxes are numbered in the order they are written. A group's `0x0042` line count is 0 for the top and 3 + 5 × its boxes for the others. No group has line records.
- **Templates.** Template 0, then the templates boxes use, in order. After the root group's number comes the top box's template again.
- **Text.** Every text uses alignment 1, size 14 and font 0, with no fill. The chart's default text style is that look when the top box has text, and otherwise the same with fill white (`FFFFFF`).
- **The title** is "Chart Title" in part 1. Every part uses the empty look, aligned 1 in parts 1 and 4, 2 in parts 2 and 5, and 0 elsewhere.
- Boxes are plain, with no connectors or shapes. The rest is as the [`.ORG` import](org.md#importing) writes it.

### The program's limits

The program also refuses:

- a file with more than 2000 records;
- one whose group table passes 146 entries: 1451 records without names import, and 1452 don't;
- a chart past the [maximum chart size](reading.md#maximum-chart-size);
- a group whose memory passes 65,500 bytes, with "Unable to complete operation. You may be out of memory or disk space." A group's boxes take about 614 bytes each with four columns, and 33 more for each further column, before measuring adds more: 40 boxes of 30 columns under one manager pass it.

These are the program's limits, not the format's. The C# importer imports such files, as it does [`.ORG` files](org.md#importing) past the size limit.

## Reading

- Split records at CR and drop LF. In a `TXT` file split fields at commas outside quotes and drop the quotes. Stop a field's text at a NUL.
- Take the number of fields from the first record. Read records only up to the first one with another number.
- Apply the 3000-byte count, and read at most 30 fields.
- Then compose the names and fields, and build the tree, as above.

## Versions

Only the 1995 build has been run. ❓ What Org Plus's text import does.

The comparison of names is Windows', not the program's. The rules above are those of Windows NT 4.0 to Windows Server 2003. Windows 95 and 98 compare names of ASCII letters, digits and punctuation the same way: case doesn't count, and hyphens and apostrophes count only after the letters. ❓ How they compare letters beyond ASCII (`é`, `ß`, `²`).

## Evidence

The text importer is the `IA*` routines ([program](../reverse-engineering/program.md#opening)), installed by `0x4BF56D` and driven by `0x4BF66D`, whose errors map to messages through `0x49C6F9`. Experiments are in `Harness/tests/test_findings.py` (`-k text_`). `Harness/orgharness/textcorpus.py` makes random files and imports them, matching columns by dragging in the dialog. The samples are made by `orgharness.generate` (`--only TextImport`).

- **Records.** `IAinit` (`0x482A83`) counts the first record's separators, quote-aware, and each later record's. `IAgetRec` (`0x483712`) reads up to CR, skips LF and toggles quoting on `"` in comma mode. A NUL is stored in the field, so `lstrcpy` stops at it. Measured: `test_text_records_and_fields`, `test_text_needs_a_carriage_return`. Samples `Quotes`, `Tab`, `LineEnds`.
- **Number of fields.** Strings `0x228` and `0x229` form the question, shown with `MB_YESNO` and the title "MSO - Import Text". `test_text_first_record_sets_the_field_count`, sample `FieldCount`.
- **3000 bytes.** The count is kept at `0x483CD2` and checked at `0x483EC5`. `test_text_record_keeps_its_fields_within_3000_bytes` uses a long manager field, which shows in no box. Field lengths 2993 and 2994 put the count at 3000 at the field's end and at its text. Sample `RecordSize`.
- **30 columns.** `IAgetRec` (`0x483712`) stores each field's offset in the record at `[ebp + n*4 - 0x88]`, with *n* unchecked (`0x483B0A`, `0x483CC5`): 30 entries, from `ebp-0x88` to `ebp-0x14`. The 31st goes to `ebp-0x10`, a temporary written before every read (`0x483F0D`), so it does no harm. The 32nd goes to `ebp-0xC`, the record buffer's pointer from `GlobalLock` (`0x4838A8`), which `0x484070` passes to `0x483628`. That routine then reads at the field's offset plus a column's, an address below 6000, at `0x4836C7`. Records are at most 3000 bytes, so the address is always in the first 64 KB, which Windows NT never maps. With 32 fields of `a0,a1,…` the read is at `0x72`. The import path sets up no exception handler: the only one is the C runtime's in the entry point (`0x523F8A`, scope table `0x5306D0`). Its filter `_XcptFilter` (`0x527273`) finds no `signal` set for `0xC0000005` (its entry at `0x5350C0` holds `SIG_DFL` after the import), so it calls `UnhandledExceptionFilter` (`0x5273C8`), and the handler (`0x5240CB`) ends the process with `_exit`. `test_text_reads_30_columns` checks the read and the empty entry. `IALayout` (`0x484904`) walks a row of the field table for each of the file's columns, though the table has 30 rows; the 31st is the next table's first, the manager's columns. A named import skips the manager's columns, and with no manager the row is empty, so either gives 30 entries. With a manager and no employee the row counts, and the 31st entry of `IALayout`'s 30-entry array (`ebp-0x2D4`, 24 bytes each, written at `0x484E3D`–`0x484E80`) puts 30 on the saved `ebp` and 1 on the return address: `ret 0x14` at `0x484F17` jumps to address 1 (`test_text_31_columns_with_only_a_manager_crash`).
- **The dialog.** `IAuserSetUp` (`0x482880`) asks the question with `MB_YESNOCANCEL` and shows `PASTEDLG`, whose static control 203 reads "Drag data up to match:". String `0x38A`, "<Empty> (Scroll Right)", appears only in the dialog's preview. The slots are the `OPWPASTELIST` control's lists: slot 0 is the manager's, slot 1 the employee's. The control's window procedure is `0x4D8725`. On `WM_LBUTTONDOWN` (`0x4D763F`) it calls `SetCapture` and sets `[0x5331B8]`. On `WM_MOUSEMOVE` (`0x4D8030`) it scrolls by the distance outside the list, at most 16, and peeks for the next mouse message (`PeekMessageA` at `0x4D82C3`, no `PM_REMOVE`) before scrolling again. On `WM_LBUTTONUP` (`0x4D869A`) it drops the column (`0x4D77D9`) and calls `ReleaseCapture`. The harness drags with the mouse as Windows delivers it (`user32.drag`, `Dialog.drag`, used by `textcorpus.match`). `test_text_dialog_drag_goes_to_the_window_with_the_capture` releases a drag over the dialog's label, and the column drops into the manager's slot. The dialog is 200 × 135 dialog units in 8-point Helv, whose base units are 6 × 13: 300 × 219 pixels inside. The list, at (10, 20, 180, 86), has a border and both scroll bars (style `0x50B10000`), so it is 252 × 122 pixels inside, and its items run from x = 140 to 252 (state `+0x24`, `+0x2C`), 16 pixels high (`+0x14`). It sets its scroll range to the height of its items with `SetScrollInfo`, and `WM_VSCROLL` (`0x4D8942`, through `0x4E4CE0`) moves its DC's viewport origin, 16 pixels a line; `WM_LBUTTONDOWN` converts the mouse with `DPtoLP`. `test_text_dialog_list_scrolls_to_the_columns_below` matches columns 22, 27 and 3 of a 30-column file (`textcorpus.drag_column`).
- **Fields.** The dialog leaves two tables. Row *r* of the first lists the columns of field *r*: [*r*] by default, all the employee's columns at the first of them, nothing at the others. The second lists the employee's and manager's columns. `IALayout` (`0x484904`) defines the fields from them through `0x4D9D6A`. `IACleanup` (`0x485060`) removes the manager's fields with `0x4D992F`. `0x483628` composes a text: for each column it skips a missing one, adds a space after the first and copies up to the NUL, with a cap of 3000 for fields and 30 (`push 0x1E`) for names. Measured: `test_text_conversion_keeps_four_fields`, `test_text_matches_names`, `test_text_compares_30_characters_of_a_name`. Samples `NameColumns`, `LongNames`, `KeptFields`, `EmployeeOnly`.
- **The conversion's fields.** `0x4997F1` takes its fields through `0x499657`, which tests each with `0x49A861`: the field is defined and of kind 0. It doesn't test whether a box fills the field: in `test_text_conversion_keeps_four_fields` fields that no box fills are kept.
- **Groups.** `0x483484` finds a group for a record: the first for the manager's name with room, room being 100 less `[0x531E50]`, which is 0. Without names the first group takes 1 box and the others 10. `IAbuildTree` (`0x48463B`) calls `0x4843FB`, which gives each box the first unplaced group of its name. It then places each remaining group with `0x4281FA` under the box `0x4BF3F5` finds, the first box with no subordinates. `0x484F1A` gives the styles by depth. A group left unreachable makes `0x4BF66D` show an empty message. Measured: `test_text_tree`, `test_text_groups_take_100_boxes`, `test_text_refuses_loops`. Samples `Managers`, `TopGroup`, `Unnamed`, `Loop` (refused, so no `.opx`).
- **Windows 95 and 98.** Wine's conformance tests of `CompareStringA` (`dlls/kernel32/tests/locale.c`, Wine 1.0 to 1.2) ran on Windows 9x, which skips their Unicode tests (`GetLocaleInfoW() isn't implemented`). They mark Windows 9x's differences with `broken(…) /* win9x */`, and the only marks in `test_CompareStringA` are for `lstrcmpA` given NULL. Its cases with `NORM_IGNORECASE`, hyphens, apostrophes and punctuation, all in ASCII, have none. None of its cases has a byte above `0x7F`. Michael Kaplan, testing `CompareStringA` on Windows 98, ME, 2000, XP and Server 2003 (Unicode mailing list, March 2003), found no difference, but only for one numeric ordering.
- **Names.** `0x483484` compares manager's names with `lstrcmpiA` at `0x483503`, and `0x4843FB` employee's names at `0x484514`. `lstrcmpiA` is `CompareStringA` with `NORM_IGNORECASE`, less 2. The emulator's comparison (`../WindowsHarness/windowsharness/collation.py`) and the C# one (`WindowsCollation`) are built from Microsoft's "Windows NT 4.0 through Windows Server 2003 Sorting Weight Table" (Download Center, id 10921). Its default table gives each character a script member, alphabetic, diacritic and case weight. Accented letters share their base letter's alphabetic weight and differ in the diacritic weight; capitals have case weight 18 (bit `0x10`) and small letters 2. Its expansions turn `Æ`, `æ`, `ß`, `Þ`, `þ`, `Œ` and `œ` into two letters. Script member 6 marks the characters word sort sets apart: `'`, `-`, the soft hyphen and the controls. The levels and the set-apart characters' weights follow Wine (`dlls/kernelbase/locale.c`), whose tests run on Windows: both comparisons give the results Wine's `CompareStringA` tests expect (`test_compare_string_matches_windows`, `WindowsCollationTests`). Superscripts ¹²³ have case weight 14 (`0x0E`) and subscripts 4: `NORM_IGNORECASE` zeroes only the case bits 3 and 4, `CASE_UPPER_MASK` `0xE7` in [MS-UCODEREF] 3.1.5.2.4 (GetWindowsSortKey), which describes this table, so a superscript keeps its bits 1 and 2 and isn't its digit. Wine zeroes the same two bits. `test_text_names_compare_as_windows_compares_them` imports names in several spellings.
- **Limits.** More than 2000 records gives error `0x2711`, and a group table of more than 146 entries error `0x2714`. The program's block resizes (`0x474064`, `0x474282`, `0x47566D`) refuse a size over `0xFFDC` with error `0x1F`, which `0x4AE776` shows as the out-of-memory message. The box measure (`0x440DAD`) grows a group's block as it lays out the group's boxes, so the sizing driver (`0x43F494`) fails while opening the imported chart. Measured with a hook on `0x47566D`: one manager with 10 boxes of 4 columns asks for 6,544 bytes, 20 boxes 12,684, 10 boxes of 8 columns 7,864; the length of the texts makes no difference. Random files 005-0031 (64 boxes of 29 columns under one manager) and 005-0166 (50 of 31) are refused this way. With the three checks raised, 40 boxes of 30 columns import.
- **Building the chart.** The C# importer (`OrgPlusTextImport`) is checked byte for byte against the program on the 13 samples. It is also checked on random files from `textcorpus.py`, and all of them match: 272 imports and 28 refusals in seed 1, 207 imports and 42 refusals in seed 3 (`--hard`), 270 imports and 30 refusals in seed 4, and 241 imports and 49 refusals in seed 5 (`--hard`). Seeds 4 and 5 have names in other spellings (`Straße` and `STRASSE`, `Émile` and `éMILE`) and match columns past the twelfth by scrolling the dialog's list. The corpus test leaves out the out-of-memory refusals, a limit the C# importer doesn't copy. The hard files have up to 230 records, up to 31 columns, quotes, NULs, long fields, 30-character names and LF CR line ends. Files the emulation can't finish are left out: one in seed 3 and eight in seed 5. Six run past the instruction budget at the same place. Each has a box wider than 32,767 view units, which the program refuses for the chart size without the probe. With that limit lifted (`textcorpus.NoSizeLimit`) its wrapping width (`[ebp-0xA0]` at `0x4E83D3`) is negative, so `0x4E74BD` fits no characters and the loop at `0x4E8390` never ends. The other two are the 31-column crash above.
