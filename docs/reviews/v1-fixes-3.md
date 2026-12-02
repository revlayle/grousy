# Review: V1 fixes 3, code from the suite's programs

Branch `v1-fixes-3` (8 commits from `main` at `972729b`), reviewed 2026-12-02.

Verdict: not ready

`dotnet test` passes on the branch (12,226 compiler tests, 8 skipped; 50 CPU tests). The new test classes also pass with `TERN_TARGET=atari`. With `TERN_TARGET=nes` two of them fail, but both have the C64 trait (`$C000` is ROM on the NES), as expected. The four items are built, and their shapes match the spec 11 rows for ordinary memory. Each 8-bit shift through the carry was checked by hand (`<< 6`: `lsr / ror / ror / and #$C0` gives `b1 b0 000000`, and the others the same way). The computed-index rewrite, the `$00`/`$FF` masks and the `bmi`/`bpl` test are correct.

The branch is not ready because the new shift shapes break spec 4's rule for volatile memory: "Every read ... of volatile memory in the source happens exactly once", and "an operation on a volatile value of more than one byte reads ... every byte once, low byte first". `main` kept both rules for these expressions. The mask code has guards for this (`ReadsVolatile`), but the shift code has none, and no shift test uses a volatile operand.

## Findings

### 1. must fix: a widened volatile byte is read twice

`CodeGen.Shifts.cs`, `WidenedShift` (k from 3 to 6, the `Simple1(e)` branch), and `ShiftedOperand16` (the `pair` from `Simple1(wb)`, then the `left && zeroHigh && k >= 3` branch, which runs `lda y.Lo` twice). `Simple1` returns a volatile byte, such as an I/O register, as a simple operand, so the shape reads it twice:

```
var r: u8 @ $D012
var t: u16
var w: u16
fn main() {
    t = (r as u16) << 4        // lda r / lsr x4 / sta t+1 / lda r / asl x4 / sta t
    w = w + ((r as u16) << 4)  // lda r ... sta _t0 / lda r ... adc w
}
```

`$D012` is the raster line, so the two reads can differ, and then the high byte and the low byte come from different values. On `main` each statement reads `r` once (`lda r / sta t / lda #0 / sta t+1`, then the shifts). Spec 11's row also says "when `b` is an expression it is worked out once", and a volatile read counts as one. Fix: when b is volatile (`ReadsVolatile`), use the form that reads b once into A or into d's low byte, in both methods. Add a test for each form with a volatile byte, checking in the listing that the byte is read once.

### 2. must fix: a volatile `u16` shifted by 7 is read high byte first

`CodeGen.Shifts.cs`, `ShiftBySeven` and `SevenIntoA` (in `ShiftedOperand16`, k = 7). Both read `v+1` before `v` for `<< 7`:

```
volatile var vw: u16 @ $C000
var t: u16
fn main() {
    t = vw << 7     // branch: lda vw+1 / lsr / lda vw / ror ...;  main: lda vw / sta t / lda vw+1 / sta t+1, then the shifts
}
```

Spec 4 (decision 2026-11-15, question 170) requires a volatile multi-byte value to be read low byte first, because hardware such as a timer latch acts on the order: the C64 CIA timer at `$DC04` latches its high byte when the low byte is read. Fix: neither shape applies to a volatile source. Copy it into d first (`ShiftBySeven` already does that for an operand that needs code) and shift there. Use the `ReadsVolatile` guard that `MaskByBytes` and `MaskTest` use. Add a listing test for `t = vw << 7`, `t = vw >> 7`, and `vw ^= vw << 7`.

### 3. suggestion: the second read in `vw ^= vw << 7` is high byte first, also on `main`

`ShiftedOperand16`'s general path (`lda y+1 / sta t / lda y`) predates the branch: on `main`, `vw ^= vw << 7` reads `vw` low byte then high byte for the target, and high byte then low byte for the operand. It is a spec 4 bug in the method this branch changed. The guard in finding 2 fixes it if it covers the whole of `ShiftedOperand16` for a volatile `y`, not only the k = 7 shapes.

### 4. suggestion: each compound assignment with a computed index takes its own frame byte

`CodeGen.Statements.cs:543` (`NewTemp(1)` in `GenAssign`). The temporary is never released, so it is not reused, and a function with ten such statements gets ten bytes in its frame. The reason given (`ReadCopiesFromSource` treats a temporary of its own like a local) is sound. Frames are shared between functions that never run at the same time, so the cost is small. If the optimizer allows it, one such temporary per function, reused by each statement, would keep the code and use one byte.

## Done when

- [ ] **Each item has its tests and matches its spec 11 row.**
  - [x] Computed index worked out once: `ComputedIndexCompoundTests` (all four kinds against C#, listing equal to the `var at` form, a volatile index read once); sieve result checked.
  - [ ] Shifts by 6 and 7, 16-bit by 7: every value tested, edge values, each kind of place, listings. Volatile operands break spec 4 (findings 1 and 2) and are not tested.
  - [ ] Widened byte shifted left: every byte for each k and five forms. A volatile byte is read twice (finding 1).
  - [x] 16-bit `&` with a `$00`/`$FF` byte: nine masks with edge values and masked-off-bit values, as a value, `&=`, an element, the tests against 0 (`bmi`/`bpl` for `$80`), a volatile word read whole.
  - [x] On all four targets: the new tests pass with `TERN_TARGET` atari (checked here), apple2 and nes (as the status says; with nes, the two C64-trait tests fail as expected).
- [x] **The benchmark baseline is rewritten with each change:** no benchmark changed, since none has these shapes; `BenchmarkTests` passes.
- [x] **The five programs pass, with their new numbers recorded:** the suite theory passes. Each README has the new numbers and each `gaps.md` has a "V1 fixes 3" section. The status reports the 20 `TERN_REAL` screenshots matching; I did not rerun them.
