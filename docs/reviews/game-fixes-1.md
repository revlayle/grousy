# Review: Game fixes 1 (`game-fixes-1`)

Branch `game-fixes-1` at `5e2632ee`, from `main` at `12b3c921`. First review.

Verdict: not ready

No wrong code was found, and every item of the milestone is there with tests. One new rule of the code generator makes some loops much slower than on `main` (finding 1): up to 68% in a small program, against the loop shape in spec 11. It is a small fix.

`dotnet test` on the branch (Debug): 14,526 compiler tests passed, 20 skipped, none failed; 51 CPU tests passed.

Also run for this review:

- The new test classes in a Release build with `GROUSY_SEEDS=5000` (10,164 tests, of which 5,000 random programs with two indexes and 5,000 with excluded handlers): all passed.
- 300 random programs of another kind, built with `main`'s compiler and the branch's, both in Release, comparing every global after the run: no difference. They have nested loops with and without `using`, `inline fn`, `linear` arrays, signed bytes added to elements of each layout, and steps by 128, 256, 512 and 3840. In all: 2,318,801 cycles on `main`, 2,176,945 on the branch, none slower. (They have few loops of the kind in finding 1.)

The `GROUSY_REAL` checks and the runs with `GROUSY_TARGET` were not repeated.

## Findings

### 1. Must fix: a loop's counter goes to memory for copies that the loop does not do on each pass

`src/Grousy.Compiler/Backend/CodeGen.TwoIndexes.cs`, `TwoIndexesSaveMore` (used by `ChooseCounterRegister`, `CodeGen.Loops.cs`).

It adds up what X and Y save for the two indexes over the loop's body, and keeps the counter in memory when that is more than 8 cycles. Statements inside an `if` count as if every pass ran them (`IndexRun.Statement` goes into `IfStmt`). Where the `if` is seldom true, each pass pays for the counter in memory and saves nothing:

```
var lx: [u8; 8]
var ly: [u8; 8]
var vx: [u8; 8]
var vy: [u8; 8]
var e: u8
var v: u8
var m: u8 = 5
fn go() { for i in 0..200 { if m == i { lx[e] = vx[v]; ly[e] = vy[v]; vx[v] = 0 } } }
fn main() { go() }
```

| `grousy run --target c64`, cycles in main | `main` | branch |
|---|---|---|
| the program above | 2,649 | 4,443 (+68%) |
| `for i in 0..200 { if q { a[e] = b[v]; b[e] = c[v]; c[e] = a[v]; m += 1 } }`, `q` false | 2,610 | 3,816 (+46%) |
| the same with `for _ in 0..200` | 2,210 | 2,816 (+27%) |

A pass that does not take the `if` was `cpx m` / `bne` / `inx` / `cpx #200` / `bne`; it is now `lda m` / `cmp i` / `bne` / `inc i` / `lda i` / `cmp #200` / `bne`.

Spec 11 gives `for _ in 0..10` as `ldx #10` ... `dex` / `bne loop`, and the design rules say that code matches section 11 or is shorter. The commit and question 263 (d) say that the counter stays in memory "where the two save more than it costs", which is not so here.

Count only what every pass runs: leave out the statements inside an `if` (its condition may count), or at least do not take the counter's register for them. The gap file's loop has no `if`, so it keeps its 62 cycles.

The cost side of the same test is a fixed 8, and a body that reads the counter pays more: `lda i` for `txa` is 1 cycle in zero page and 2 elsewhere, for each read. `for i in 0..8 { lx[e] = vx[v]; ly[e] = vy[v]; vx[v] = 0; m = i }` is about 1 cycle a pass slower by its listing. Counting the reads would settle that too.

Tests: the first program and the `for _` one, with the counter in X; and one with the copies outside an `if`, as now.

### 2. Suggestion: a handler that saves Y anyway still does without it

`CodeGen.TwoIndexes.cs`, `ChooseIndexRegisters`, the line `if (InHandler && 3 * (run.Turns - 2) <= 13) return end;`.

The 13 cycles are the cost of saving Y. A handler with a call in it saves A, X and Y whatever its code uses (spec 6.3: any `jsr` counts as changing all three), so there Y costs nothing, but the two indexes still do not get X and Y:

```
interrupt fn irq() { f(); lx[e] = vx[v]; ly[e] = vy[v]; vx[v] = 0; ly[e] = m }
```

This loads X six times (`ldx v` / `ldx e` in turn) between `tya` / `pha` and `pla` / `tay`. The shape of spec 11 has two loads, 12 cycles less. The same copies in a loop with a call in it lose that on every pass. A handler that calls a routine is the usual kind.

Leave the 13 out where the handler has a call, or where its `saves` lists Y: it is then saved in any case.

## Checked, with no finding

- **Two routines at one address:** `RegisterUse` and `CodeGen.Callees` take what all of them keep. No other table in the compiler is keyed by a routine's address.
- **`w += v as i16`:** right for a `v` that is a byte of `w` itself, for an element with `v` at the same index, another index, through a pointer and from a call; `volatile` places keep the two-byte add. In a release build the index is loaded (the fault that `docs/status.md` describes).
- **`t[e] = q[v]` with no temporary:** differs from before only for two arrays whose 16-bit elements share one byte, which spec 4 does not support; `t[e] = q[e] + 1` was so on `main` already.
- **`include_bytes` into structs:** exact sizes, `_`, a file of more than 256 records (the usual error for long arrays), and the errors. The code moved to `Checker.InitialValues.cs` is otherwise unchanged.
- **`excludes`:** the placement of frames in `Allocator.FrameOffsets` read through, for functions that only excluded handlers share, and with a third handler that is not excluded; the private-variable error, volatile globals and the report's list all use the same test for two roots. Parts, order after `saves`, and each error are as 6.3 says.
- **Several modules in one overlay:** built as a project on the C64, with the two modules calling each other: one file, both listed in the report, labels and listing right, no unused-import warning for either. The errors match 8.5.
- **The report's line:** direct use, through another module, and none where resident code uses the module.
- **Method and file lengths:** `Gen16` is 123 lines, with its reason in `docs/status.md`; no source file touched is over 1,000 lines.

## Provisional choices (question 263)

None is costly to undo, so none becomes blocking.

- (a), (b), (c), (e): sensible, and cheap to change.
- (d): the rule is reasonable; what it counts is findings 1 and 2.
- (f): this is what 8.4 says. Programs with such an area name stop building, with an error that says to rename the area, so the next release's notes should name it.

## Done when

- [x] The crash, with `export` and with `implements`, and what `keeps` says then (`SharedAddressTests`, `ImplementsTests`).
- [x] The code shapes at the edges: the signed byte's values with carries and borrows, the index in X and in Y, each layout, `volatile`.
- [ ] Two indexes in memory: the shape is there and the results are right, but finding 1 makes other loops slower.
- [x] A struct from a file with 16-bit fields, a gap and an array field, read by the program and by a `const fn`, and the wrong sizes.
- [x] Two excluded handlers that share a private variable and frames, three handlers with one pair not excluded, and each error.
- [x] An overlay of two modules on the C64, Atari and Apple II, loaded over another one, with variables set again and fixed `data` in both.
- [x] The report's line for direct use, use through another module, and none where resident code uses the module too.
- [x] The skill, the editor's grammar, completion and hover.
- [x] The baselines that moved are rewritten, with totals in the commit message (the benchmarks did not move).
- [x] The six programs of the gap file build and run (`EmberlineGapTests`).
