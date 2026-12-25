# Review: Game fixes 1, follow-up (`game-fixes-1`)

Branch `game-fixes-1` at `2c891243`, with `main` at `c33cb134` merged in. Second review, after `game-fixes-1.md`. It covers the commit that fixes that review's findings (`CodeGen.TwoIndexes.cs` and its tests); the rest of the branch has not changed since the first review.

Verdict: ready

The must-fix item and the suggestion of the first review are fixed, with tests. No wrong code was found. Two small suggestions are left, both about when a handler takes Y: at most 13 cycles for each interrupt.

`dotnet test` on the branch (Debug): 14,562 compiler tests passed, 20 skipped, none failed; 51 CPU tests passed.

Also run for this review:

- `TwoIndexesTests` in a Release build with `GROUSY_SEEDS=3000` (6,027 tests): all passed.
- About 5,600 random programs built with `main`'s compiler and the branch's, both in Release, comparing the globals and the cycles: loops with copies in and out of `if`, `&&`, `||`, `continue`, `break`, an inner loop, reads of the counter, calls and inline calls. 3,600 were a mix, about 60% functions and 40% handlers; 2,000 more were handlers with indexes that only the handler uses. No result differs. The two large runs (3,500 mixed programs, 2,000 handlers) take 63,095,793 cycles on `main` and 61,766,227 on the branch. 84 of those 5,500 are slower, by at most 9%; see "Checked".

The `GROUSY_REAL` checks and the runs with `GROUSY_TARGET` were not repeated.

## The first review's findings

1. **Must fix, a loop's counter in memory for copies that few passes do: fixed.** The first program takes `main`'s 2,649 cycles again. `TurnsOfEveryPass` leaves out what is in an `if`, right of `&&` or `||`, or after a `continue`, and each read of the counter counts 2 cycles against it. The tests are the ones asked for, and a random one against `using X`.
2. **Suggestion, a handler that saves Y anyway: fixed** for a call by name, also through an `inline fn`, a part, or `jsr f` in assembly (139 to 127 cycles in the program below). A call by address is left: suggestion 1.

## Findings

### 1. Suggestion: `HasJsr` misses a `jsr` to an address, and takes a `jmp` for a `jsr`

`src/Grousy.Compiler/Backend/CodeGen.TwoIndexes.cs:38`, `HasJsr`.

It looks at `Callees`, the functions named in the body. That is not the same as "has a `jsr`", which is what its comment and spec 6.3 say:

| Handler (`three` is `lx[e] = vx[v]; ly[e] = vy[v]; vx[v] = 0; ly[e] = m`), cycles in main | `main` | branch |
|---|---|---|
| `f(); three` | 139 | 127 |
| `asm { jsr $C000 }; three` | 134 | 134 |
| `lx[e] = vx[v]; ly[e] = 0; vx[v] = 1; if m == 9 { asm { jmp f } }`, `m` 3 | 98 | 106 |

- **`asm { jsr $C000 }`** saves A, X and Y, but the two indexes do not get X and Y. A handler that calls a music player by its address (`jsr $1003`) is a usual kind on the C64.
- **`asm { jmp f }`** counts as a call, so the handler saves and restores Y only for the two indexes, 8 cycles more than they save. Spec 6.3 says that a `jmp` does not count as a `jsr` (there, for `cld`).

Look at the `asm` blocks' instructions for a `jsr`, whatever its operand, and count from `Callees` only the calls that are not in assembly. Tests: the two handlers above.

### 2. Suggestion: a handler saves Y for copies in an `if` that is seldom true

`CodeGen.TwoIndexes.cs:44`, `TakesBothRegisters`.

It is finding 1 of the first review again, for the 13 cycles of saving Y: the turns count even when the copies are in an `if`, and the handler pays for Y on each interrupt. `interrupt fn irq() { if m == 9 { three; lx[e] = vy[v]; ly[e] = vx[v] } }`:

| Cycles in main | `main` | branch |
|---|---|---|
| `m` is 3, the copies are not done | 66 | 77 |
| the copies are done | 146 | 133 |

A handler that does its work once in several interrupts is common, and its raster time is often tight. Where only Y's saving is at stake (`!HandlerSavesY`), count only the turns that each interrupt does: `TurnsOfEveryPass`, and none for statements in a nested block of an `if`. The cost is small and fixed, so leaving it is acceptable too; then question 263 (d) should say so.

## Checked, with no finding

- **The slower programs** (84 of 5,500). The listings of eleven were read, the slowest ones among them. None has a counter that moved to memory. The causes there are: the index that an inner loop uses was left in X by the statements before it on `main`, by chance, and is now in Y, so the inner loop loads it (3 cycles a pass); `inx` for `e + 1` became `tya` / `clc` / `adc` / `tax`, since `e` is in Y; and arrays that moved over a page. The same choice helps other programs as often: `lx[e] = vx[v]; ly[e] = vy[v]; while n < 100 { lx[e] += 2; n += 1 }` goes from 2,152 to 1,846 cycles.
- **`AfterContinue`** is not put back when a statement does not fit the run. That is right: the run ends there, and the caller looks at the statement again.
- **`saves`** without Y: never chosen, also in a loop. With Y in the list: taken.
- **A handler's volatile indexes** (used by main or another handler too): read each time, as before.
- **The skill** (`costs.md`) says nothing that the fix changed.

## Provisional choices (question 263)

(d) now says what is counted; the others are as in the first review. None is costly to undo, so none becomes blocking.

## Done when

- [x] The crash, with `export` and with `implements`, and what `keeps` says then.
- [x] The code shapes at the edges.
- [x] Two indexes in memory: open in the first review, now met.
- [x] A struct from a file, read by the program and by a `const fn`, and the wrong sizes.
- [x] Two excluded handlers that share a private variable and frames, three with one pair not excluded, and each error.
- [x] An overlay of two modules on the C64, Atari and Apple II.
- [x] The report's line for a module that only one overlay or bank uses.
- [x] The skill, the editor's grammar, completion and hover.
- [x] The baselines that moved are rewritten (the benchmarks did not move).
- [x] The six programs of the gap file build and run.
