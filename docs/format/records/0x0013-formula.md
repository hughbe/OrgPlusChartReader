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

| # | Name | Result |
|---|---|---|
| 0 | `avg` | average |
| 1 | `cnt` | count of the boxes whose value isn't zero |
| 2 | `cmp` | count of every box in the scope |
| 3 | `fot` | fraction of total: this box's value ÷ the sum over the scope. A zero total gives 0, or 1e300 when the box's own value isn't zero. |
| 4 | `max` | maximum |
| 5 | `min` | minimum |
| 6 | `prd` | product |
| 7 | `std` | standard deviation |
| 8 | `sum` | sum |
| 9 | `var` | variance |

### Scopes

| # | Name | The boxes it covers |
|---|---|---|
| 0 | `ame` | all the managers above the box |
| 1 | `ami` | all the managers above the box, and the box |
| 2 | `brn` | the box's whole branch, the box included |
| 3 | `bre` | the box's branch without the box |
| 4 | `sib` | the boxes in the box's group, itself included |
| 5 | `mgr` | the box's immediate manager |
| 6 | `sub` | the box's direct subordinates |
| 7 | `sui` | the direct subordinates and the box |
| 8 | `all` | every box |
| 9 | `lvl` | the boxes on the box's level |
| 10 | `top` | the top of the chart: the root group's boxes |

A trailing `i` means the box itself is included, and `e` that it is excluded.

🟡 The expansions of the abbreviations (all managers, branch, siblings and so on) are inferred from how the code walks the tree. The 1995 build has no user-interface text for formulas to confirm them, and it can't run them: its recalculation routine is disabled.

### Which boxes count

A box's field is added to a calculation only when all of these hold:

- the field's "counts in calculations" flag is set ([`0x0099`](0x0099-field-flags.md) bit 1);
- the box isn't excluded ([`0x009A`](0x009a-exclude-from-calculations.md));
- the box isn't hidden ([`0x0051`](0x0051-box.md) offset 6).

## Predefined formulas

Three (function, scope) pairs are stored as a code at offset 2 instead of a string, when the formula's field is the one numbered six below the field that owns the formula. Offset 4 then holds the field number.

| Offset 2 | Formula |
|---|---|
| 2 | `@var(brn, …)` |
| 3 | `@cnt(brn, …)` |
| 4 | `@std(ami, …)` |

## Versions

| Program | Formulas |
|---|---|
| Org Plus | writes and evaluates them |
| the 1995 build | can write the record but never has one to write; never reads it; can't evaluate |

## Evidence

- The function meanings come from the program's evaluator, which accumulates over each box in the scope and then finishes the result. `std` and `var` keep a sum of squares.
- The scopes come from the recalculation routine at `0x50763A`, which runs one tree walker per scope. Each walker carries an accumulator down the tree and works out a box's result before or after adding the box's own value:
  - `mgr` resets the accumulator, adds the box and passes it to each subordinate. `ame` never resets. `ami` adds the box's own value before working out its result.
  - `sub` adds each direct subordinate and then works out the result. `sui` also adds the box's own value.
  - `brn` and `bre` collect totals from the whole subtree.
  - `sib` resets once per group. `lvl` collects per level. `all` collects over every box. `top` adds only the root group's boxes and gives that result to every box.
- The accumulator is at `0x502CA8`.
- That routine's first instructions clear its output, set its result to 0 and jump to its exit, so it never runs in this build. Re-enabling it wouldn't help: the reader never loads a formula, so no chart the build opens has one. See [the program's internals](../../reverse-engineering/program.md#the-property-interface) for the properties the walkers use.
