# Review: V1 fixes 3, second follow-up

Branch `v1-fixes-3` at `406a947`, reviewed 2026-12-02. This review covers the fix since `docs/reviews/v1-fixes-3-followup.md` (`7128b3f`, `406a947`, and the merge of `main` in `7370ada`).

Verdict: ready

`dotnet test` passes on the branch (12,241 compiler tests, 8 skipped; 50 CPU tests). The follow-up's must-fix finding is fixed: `ShiftedOperand16` (`CodeGen.Shifts.cs:154`) now skips the no-temporary by-7 shape for `<<` when the other operand reads a volatile, so the temporary path combines the low byte first. The `is ... or ... && !(...)` condition binds as `(b.Op is A or B or C) && !(...)`, as intended. The four statements of the follow-up are in `VolatileShiftTests.Cases` with the bus-read order `C000 C001`, and a listing test pins `t = vw ^ (w << 7)`.

I compiled more cases than the tests hold; each reads `vw` once, low byte first, and a volatile destination is written once per byte, low byte first:
- `vw |= (r as u16) << 7` (a widened byte, the zero-high form of `SevenIntoA`)
- `t = vw & ((r as u16) << 7)`
- `vw ^= w >> 7` (the no-temporary shape, which uses x low byte first and so keeps it)
- `t = (w << 7) + vw` (`+` never took the no-temporary shape)

The one open finding is a suggestion carried from the first review.

## Findings

### 1. suggestion: each compound assignment with a computed index takes its own frame byte (still open)

First review, finding 4; follow-up, finding 2. `CodeGen.Statements.cs` (`NewTemp(1)` in `GenAssign`) is unchanged, and the status lists it as open for a `/code` round before the merge. Ten such statements in one function take ten frame bytes. Reusing one temporary per function would keep the code the same and use one byte.

## Earlier reviews' findings

- [x] Follow-up 1, must fix (`x op (y << 7)` with `&`, `|`, `^` reads a volatile x high byte first): fixed in `7128b3f` and tested (values, bus-read order, listing).
- [ ] Follow-up 2 / first review 4, suggestion (one frame byte per statement): not done (finding 1 above).
- [x] First review 1 to 3: fixed (see the follow-up); the tests still pass.

## Done when

- [x] **Each item has its tests and matches its spec 11 row.**
  - [x] Computed index worked out once.
  - [x] Shifts by 6 and 7, 16-bit by 7: ordinary operands, volatile shifted operands and volatile other operands are read once, low byte first, and tested.
  - [x] Widened byte shifted left: a volatile byte is read once, and that is tested.
  - [x] 16-bit `&` with a `$00`/`$FF` byte.
  - [x] On all four targets: the status reports the new tests passing with `TERN_TARGET` atari, apple2 and nes; `VolatileShiftTests` (C64 trait) also passes on atari.
- [x] **The benchmark baseline is rewritten with each change:** no benchmark changed, and `BenchmarkTests` passes.
- [x] **The five programs pass, with their new numbers recorded:** unchanged by the fix; the suite theory passes.
