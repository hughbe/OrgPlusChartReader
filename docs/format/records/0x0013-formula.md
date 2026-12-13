# `0x0013` Formula

The formula of a calculated field: an Org Plus feature that rolls numbers up the chart, such as a head count for each branch.

| | |
|---|---|
| Length | variable |
| Found in | `0x4008` (field definitions), when the field has a formula |
| Status | program only; ignored on read |
| C# | `FormulaRecord` |

The 1995 build carries Org Plus's code for writing this record, but nothing in its open path reads it, and since it turns every amount field into a text field it never has a formula to write. The record matters only to a reader of files from Org Plus.

## Layout

| Offset | Type | Field |
|---|---|---|
| 0 | u16 | 5: the length of the fixed part, which is also the offset of the formula string |
| 2 | u16 | 0 for a formula string; 2, 3 or 4 for one of three predefined formulas |
| 4 | u8 | for a predefined formula, a field number; otherwise `0xFF` |
| 5 | string | the formula, when offset 2 is 0 |

## The formula string

```
@function(scope,<01><field>)
```

The field reference is the byte `0x01` followed by the field's number as a raw byte. So `@sum(sub,` `01 02` `)` sums field 2 over a box's direct subordinates.

### Functions

The function's number is what Org Plus stores for it; the name is in the formula string, and the last column is what Org Plus for Windows 3.0 calls it in its Formula dialog.

| # | Name | Result | Called |
|---|---|---|---|
| 1 | `avg` | average | Average |
| 2 | `cnt` | count of every box in the scope | Count |
| 3 | `cmp` | count of the boxes whose value isn't zero | Non-zero Count |
| 4 | `fot` | fraction of total: this box's value ÷ the sum over the scope. A zero total gives 0, or 1e300 when the box's own value isn't zero. | Fraction of Total |
| 5 | `max` | maximum | Maximum |
| 6 | `min` | minimum | Minimum |
| 7 | `prd` | product | Product |
| 8 | `std` | standard deviation | Standard Deviation |
| 9 | `sum` | sum | Total |
| 10 | `var` | variance | Variance |

Count doesn't read the field's values. When a chart has no amount fields, Count is the only function the dialog offers.

### Scopes

| # | Name | Called | The boxes it covers |
|---|---|---|---|
| 0 | `ame` | All Mgrs Exclusive | all the managers above the box |
| 1 | `ami` | All Mgrs Inclusive | all the managers above the box, and the box |
| 2 | `brn` | Branch and Mgr | the box's whole branch, the box included |
| 3 | `bre` | Branch Excl. Mgr | the box's branch without the box |
| 4 | `sib` | Co-workers | the boxes in the box's group, itself included |
| 5 | `mgr` | Current Mgr | the box's immediate manager |
| 6 | `sub` | Dir Subordinates | the box's direct subordinates |
| 7 | `sui` | Dir Sub and Mgr | the direct subordinates and the box |
| 8 | `all` | Entire Chart | every box |
| 9 | `lvl` | Level | the boxes on the box's level |
| 10 | `top` | Top of Chart | the top of the chart: the root group's boxes |

A trailing `i` means the box itself is included, and `e` that it is excluded. "Mgr" in a scope's name is the box itself, as the manager of its branch or subordinates.

### Which boxes count

A box's field is added to a calculation only when all of these hold:

- the field's "counts in calculations" flag is set ([`0x0099`](0x0099-field-flags.md) bit 1);
- the box isn't excluded ([`0x009A`](0x009a-exclude-from-calculations.md));
- the box isn't hidden ([`0x0051`](0x0051-box.md) offset 6).

## Predefined formulas

Three (function, scope) pairs are stored as a code at offset 2 instead of a string, when the formula's field is the one numbered six below the field that owns the formula. Offset 4 then holds the field number.

| Offset 2 | Formula |
|---|---|
| 2 | `@sum(brn, …)` |
| 3 | `@avg(brn, …)` |
| 4 | `@prd(ami, …)` |

## Versions

| Program | Formulas |
|---|---|
| Org Plus for Windows 3.0 | writes, reads and evaluates them; keeps their [calculation order](0x1000-preserved.md) |
| the 1995 build | can write the record but never has one to write; never reads it; can't evaluate |

Org Plus for Windows 3.0 works a chart's formulas out again after a change unless its `OrgPlus.ini` sets `SuppressAutoRecalc`. Its six sample files have no formulas.

## Evidence

- The function meanings come from the 1995 build's evaluator, which accumulates over each box in the scope and then finishes the result. `std` and `var` keep a sum of squares.
- The scopes come from the recalculation routine at `0x50763A`, which runs one tree walker per scope. Each walker carries an accumulator down the tree and works out a box's result before or after adding the box's own value:
  - `mgr` resets the accumulator, adds the box and passes it to each subordinate. `ame` never resets. `ami` adds the box's own value before working out its result.
  - `sub` adds each direct subordinate and then works out the result. `sui` also adds the box's own value.
  - `brn` and `bre` collect totals from the whole subtree.
  - `sib` resets once per group. `lvl` collects per level. `all` collects over every box. `top` adds only the root group's boxes and gives that result to every box.
- The accumulator is at `0x502CA8`.
- That routine's first instructions clear its output, set its result to 0 and jump to its exit, so it never runs in this build. Re-enabling it wouldn't help: the reader never loads a formula, so no chart the build opens has one. See [the program's internals](../../reverse-engineering/program.md#the-property-interface) for the properties the walkers use.
- The numbering is 1-based in both programs. The 1995 build's accumulator decrements the function before its jump table (`0x502E7B`); its count cases test the undecremented value, adding 1 for 2 at `0x502EE4` and, for 3, only when the value isn't 0.0 (`fcomp` at `0x502EEF`). Org Plus for Windows 3.0's accumulator `24:199E` does the same: the jump table at `24:1C2C` is indexed by function − 1, and `24:1C8F` adds 1 to the count for 2 and, for 3, only for a value that isn't 0.0 (`DS:0x326E`); for 2 it doesn't read the value (`24:19AB`). Its formula composer `24:5E08` picks the function's name by function − 1 (`24:5E80`, jump table `24:5FA1`: `avg`, `cnt`, `cmp`, `fot`, `max`, `min`, `prd`, `std`, `sum`, `var`) and the scope's by its number (`24:5FCA`, jump table `24:60F9`), from the strings at `DS:0x1E66`–`0x1ED4`.
- The names in the dialog are Org Plus for Windows 3.0's string resources 9001–9010 (functions) and 9016–9026 (scopes). The Formula dialog `23:E192` fills its function list (control `0x3FF`) with 9000 + 1 to 10, or only 9002 when the chart has no amount fields, and its scope list (control `0x401`) with 9016 + 0 to 10 (`23:E9B8`).
- Org Plus for Windows 3.0 evaluates each scope with its own walker, chosen by the jump table at `24:7542` in `24:6F98`: `ame` `24:87BA`, `ami` `24:8652`, `brn` `24:7966`, `bre` `24:7C0A`, `sib` `24:7574`, `mgr` `24:8518`, `sub` `24:80D4`, `sui` `24:7E72`, `all` `24:82D8`, `lvl` `24:7808`, `top` `24:88E6`.
- The record builder `24:50B0` writes 5 at offset 0, then the predefined code (or 0) and the field (or `0xFF`), and the string from offset 5. It uses a code when the source field is the owner's number less 6 and the pair is (9, 2) for 2, (1, 2) for 3 or (7, 1) for 4.
