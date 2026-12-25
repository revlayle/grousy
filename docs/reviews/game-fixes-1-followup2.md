# Review: Game fixes 1, second follow-up (`game-fixes-1`)

Branch `game-fixes-1` at `95f668fc`, with `main` at `94cba09b` merged in. Third review, after `game-fixes-1.md` and `game-fixes-1-followup.md`. It covers the last commit, which takes up the two suggestions of the second review; the rest of the branch has not changed since then.

Verdict: ready

Both suggestions are fixed, with tests, and no wrong code was found. There are no new findings.

`dotnet test` on the branch (Debug): 14,617 compiler tests passed, 20 skipped, none failed; 51 CPU tests passed.

Also run for this review:

- `TwoIndexesTests` in a Release build with `GROUSY_SEEDS=3000` (9,058 tests): all passed.
- 1,200 random handlers, 12 interrupts each, built in Release with the compilers of `main`, of the second review (`2c891243`) and of the branch, comparing the globals and the cycles. They have `if`, `else`, `match`, `&&`, `||`, loops, `return`, `break`, `continue`, a sum with its carry test, calls, `jsr` and `jmp` in assembly, an `inline fn` with a `return`, and some have `saves A, X, Y`. No result differs. In all: 3,720,721 cycles on `main`, 3,668,031 at the second review, 3,667,242 now. Against `main`, 331 are faster and 8 slower, by at most 3.5%; those 8 take the same cycles as at the second review.

The `GROUSY_REAL` checks and the runs with `GROUSY_TARGET` were not repeated.

## The earlier reviews' findings

1. **First review, must fix (a loop's counter in memory):** fixed, as the second review found. Its code is unchanged except for the question about Y in a handler.
2. **First review, suggestion (a handler that saves Y anyway):** fixed.
3. **Second review, suggestion 1 (`HasJsr`):** fixed. The checker records a `jsr` where it sees one (`FunctionSymbol.HasJsr`): to an address counts; a `jmp`, an address taken, and a call in code left out do not.
4. **Second review, suggestion 2 (copies in an `if`):** fixed (`_mayBeLeftOut`), also for `match`, the right of `&&` and `||`, and code after a `return`.

## Findings

None.

## Checked, with no finding

- **The cost of suggestion 2's fix:** a loop with the two indexes inside an `if` of a handler no longer gets X and Y when the handler does not save Y anyway. The worst of the 1,200 goes from 5,964 to 7,170 cycles for 12 interrupts, which is what `main` takes. `docs/status.md` says so, and names the way out (`saves A, X, Y`).
- **`_mayBeLeftOut`** is put back at the end of each block and after each branch, so a `return` in a copied `inline fn` does not affect the code after the copy. It is only a choice of register, so a wrong guess cannot give wrong code.
- **An `inline fn` with a constant argument:** an `if` or a `return` that the argument decides (`inline fn g(k: u8) { if k == 0 { f() }; ... }` with `g(1)`) still counts as undecided, so the handler may save Y for a call that is not there. The program tried was 1 cycle an interrupt faster than on `main`; by the rule's own count the loss is at most 10 cycles. Too rare and small to change.

## Provisional choices (question 263)

(d) now describes the rule as it is. None is costly to undo, so none becomes blocking.

## Done when

- [x] The crash, with `export` and with `implements`, and what `keeps` says then.
- [x] The code shapes at the edges, two indexes in memory included.
- [x] A struct from a file, read by the program and by a `const fn`, and the wrong sizes.
- [x] Two excluded handlers that share a private variable and frames, three with one pair not excluded, and each error.
- [x] An overlay of two modules on the C64, Atari and Apple II.
- [x] The report's line for a module that only one overlay or bank uses.
- [x] The skill, the editor's grammar, completion and hover.
- [x] The baselines that moved are rewritten (the benchmarks did not move).
- [x] The six programs of the gap file build and run.
