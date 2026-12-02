# Review: V1 fixes 3, third follow-up

Branch `v1-fixes-3` at `89ff13c`, reviewed 2026-12-02. This review covers the change since `docs/reviews/v1-fixes-3-followup2.md`: `3d66b58` (a function's computed-index compound assignments share one temporary) and the status update `89ff13c`.

Verdict: ready

`dotnet test` passes on the branch (12,242 compiler tests, 8 skipped; 50 CPU tests). The second follow-up's one finding, a suggestion carried from the first review, is fixed: `GenAssign` (`CodeGen.Statements.cs:544`) takes one temporary per function from `_indexTemps` and only makes a new one when that temporary is in use (`_indexTempsBusy`). The temporary is made by `NewTemp`, so it lives in `_ctx.Function`'s frame, the same function the dictionary is keyed by; an inline function's statements share a temporary in the inline function's frame, which each caller gets its own copy of, as before. `DropUnnamedFrameVariables` still drops the temporary when the optimizer kept every index in X. The new test checks ten statements in one function store into one byte before `jsr g`, with values against C#.

I compiled and ran a probe the tests do not hold: an inline `h` with two computed-index compound assignments whose values call `g`, called from the value of computed-index compound assignments in `main` and in `f` (twice), plus one in a loop in `f`. The listing has one temporary each for `main` (`main._t0`), `f` (`f._t2`, used by all three of `f`'s statements) and `h` (`main.h._t1`, `f.h._t1`, shared by both statements of each copy); `main._t0` and `f._t2` are at different addresses, since `main` calls `f`. The values of `a` and `b` after the run match a hand computation (`a[3]=7, a[7]=9, a[11]=9, a[13]=4, a[15]=10, a[25]=9, b[13]=9, b[14]=12`).

No benchmark or skill output changed.

## Findings

None.

## Earlier reviews' findings

- [x] Second follow-up 1 / follow-up 2 / first review 4, suggestion (one frame byte per computed-index compound assignment): fixed in `3d66b58` and tested.
- [x] Follow-up 1, must fix (`x op (y << 7)` reads a volatile x high byte first): fixed in `7128b3f`; its tests still pass.
- [x] First review 1 to 3: fixed in `38f82bf`; their tests still pass.

## Done when

- [x] **Each item has its tests and matches its spec 11 row.** Unchanged by this round, which changes only the frame, not the code; the status reports `ComputedIndexCompoundTests` passing with `TERN_TARGET` atari, apple2 and nes.
- [x] **The benchmark baseline is rewritten with each change:** no benchmark changed, and `BenchmarkTests` passes.
- [x] **The five programs pass, with their new numbers recorded:** unchanged by this round; the suite theory passes.
