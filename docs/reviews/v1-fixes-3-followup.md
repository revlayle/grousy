# Review: V1 fixes 3, follow-up

Branch `v1-fixes-3` at `41a50d9`, reviewed 2026-12-02. This review covers the fixes since `docs/reviews/v1-fixes-3.md` (`38f82bf`, `41a50d9`, and the merge of `main` in `3909cf1`).

Verdict: not ready

`dotnet test` passes on the branch (12,237 compiler tests, 8 skipped; 50 CPU tests). The two must-fix findings of the first review are fixed, and so is suggestion 3. I compiled more cases than the new tests hold, and they keep spec 4's rules:
- `vw = vw << 7`, `vw = vw >> 7` and `vw <<= 7` read `vw` once, low byte first, and write it once, low byte first.
- A volatile destination (`vt = (r as u16) << 4`, `vt = vw << 7`) is written once per byte, through a temporary.
- `(q as u16) + ((r as u16) << 4)` reads `q` before `r` (source order, spec 4).
- `(r as u16) << 7` and `<< 2` read `r` once.

The branch is still not ready. The new by-7 shape for `&`, `|` and `^` reads a volatile *other* operand high byte first. The first review's guard covers only the shifted operand. `main` reads these operands low byte first.

## Findings

### 1. must fix: `x op (y << 7)` with `&`, `|` or `^` reads a volatile x high byte first

`CodeGen.Shifts.cs:152-160`, in `ShiftedOperand16` (the "no carry between the bytes" branch, added in `49ea2cb`). For `<<`, it combines the high byte first (`x(lm, 1)`, then `x(lm, 0)`). The guard added in `38f82bf` (line 134) checks only `s.Left`, the shifted operand. It does not check `other`, which `InPlace16` accepts even when it is volatile. Compiled on the branch:

```
volatile var vw: u16 @ $C000
var w: u16
var t: u16
fn f1() { vw ^= w << 7 }        // lda w+1 / lsr / lda w / ror / eor vw+1 / ... / eor vw / sta vw / ... sta vw+1
fn f2() { vw &= w << 7 }        // and vw+1, then and vw
fn f3() { t = vw ^ (w << 7) }   // eor vw+1, then eor vw
fn f4() { t = (w << 7) | vw }   // ora vw+1, then ora vw
```

On `main`, `vw ^= w << 7` reads `eor vw` and then `eor vw+1`. Spec 4 (decision 2026-11-15, question 170) says a volatile value of more than one byte is read "every byte once, low byte first", because hardware acts on that order (the CIA timer latch at `$DC04`). The `>> 7` form (`vw ^= w >> 7`) reads `vw` low byte first. The writes are correct: a volatile destination goes through a temporary and is stored low byte first.

`VolatileShiftTests` tests volatile shifted operands only (`w ^= vw << 7`, `vw ^= vw << 7`), not a volatile other operand with a plain shifted one.

Fix: in the k = 7 `&`/`|`/`^` branch, when `left` and `ReadsVolatile(other)`, use the temporary path at line 172 (`SevenIntoA / sta t / lda #0 / ror`, then low byte, then high byte), or return false. Add the four statements above to `VolatileShiftTests.Cases`, with the bus-read order `C000 C001`.

### 2. suggestion: each compound assignment with a computed index takes its own frame byte (still open)

First review, finding 4. `CodeGen.Statements.cs` (`NewTemp(1)` in `GenAssign`) is unchanged, and the status lists it as open. Ten such statements in one function take ten frame bytes. Reusing one temporary per function would keep the code the same and use one byte.

## Earlier review's findings

- [x] 1, must fix (a widened volatile byte read twice): fixed. `WidenedShift` skips the read-twice form for a volatile b, and `ShiftedOperand16` rejects a volatile shifted operand. Tested in `VolatileShiftTests`: values, the bus-read order, and the listings.
- [x] 2, must fix (a volatile `u16` by 7 read high byte first): fixed. `ShiftBySeven` copies a volatile v into d first. I also checked it with v = d and with a volatile d.
- [x] 3, suggestion (`vw ^= vw << 7`): fixed by the same guard. The test checks the reads and that each byte is written once.
- [ ] 4, suggestion (one frame byte per statement): not done (finding 2 above).

## Done when

- [ ] **Each item has its tests and matches its spec 11 row.**
  - [x] Computed index worked out once (see the first review).
  - [ ] Shifts by 6 and 7, 16-bit by 7: ordinary and volatile shifted operands are now correct. A volatile other operand of the `&`/`|`/`^` by-7 shape is read high byte first (finding 1).
  - [x] Widened byte shifted left: a volatile byte is read once, and that is tested.
  - [x] 16-bit `&` with a `$00`/`$FF` byte (see the first review).
  - [x] On all four targets: the status reports the new tests passing with `TERN_TARGET` atari, apple2 and nes. `VolatileShiftTests` has the C64 trait, and the status reports it passing on atari.
- [x] **The benchmark baseline is rewritten with each change:** no benchmark changed, and `BenchmarkTests` passes.
- [x] **The five programs pass, with their new numbers recorded:** unchanged by the fixes. The suite theory passes.
