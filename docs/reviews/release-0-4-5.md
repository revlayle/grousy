# Review: Release 0.4.5 (`release-0-4-5`)

Branch `release-0-4-5` at `6c55c2f0`, from `main` at `16c7570e`. Scope: roadmap "Release 0.4.5"; decisions 2026-12-23 and 2026-12-24; spec 4, 6.2, 10 and 11.

Verdict: not ready

The milestone's own items are built as the spec says, and their tests pass. One must-fix: 16-bit code that 0.4.1 compiles right gives a wrong result in this release. The fault came to `main` with an earlier milestone, not with this branch. It is in the method whose terms this branch changes (`ZeroLowTermInto`), and 0.4.5 would be the first release that has it.

## Findings

### 1. Must fix: a 16-bit result is stored before a pointer that points at it is read

`src/Grousy.Compiler/Backend/CodeGen.cs:576` (`ReadsVar`), used by `ZeroLowTermInto` (`CodeGen.Bits.cs`, `termFirst`) and by the other shapes that store one byte early.

`ReadsVar(e, d)` says whether an expression reads the destination. It looks only at names, so a read through a pointer never counts, though the pointer may point at the destination. The low byte is then stored first, and the pointer reads the new byte.

```
var t: u16
var u: u16 = $12F3
var p: ptr u16

fn main() {
    p = addr(t)
    t = $1234
    t = u + (p[0] << 8)
}
```

`t` must be `$46F3`. 0.4.1 gives `$46F3`; `main` and the branch give `$05F3`:

```
lda u / sta t / ldy #$00 / lda (p),y / sta main._t0 / iny / lda (p),y / lda main._t0 / clc / adc u+1 / sta t+1
```

Nothing in spec 4 or in the known limitations excludes this: it is the same address, not one byte apart, and memory behind a pointer counts as volatile.

- **Wrong on the branch and right in 0.4.1** (14 of the 28 forms tried): `u + (p[0] << 8)`, also with `|`, `^`, `-`, `<< 9`, the shift on the left, `p[i]` and a field through a pointer; `(c as u16) | (p[0] << 8)`; `(u + 1) | (p[0] << 8)`; `u + (b[0] as u16 << 8)` with `b: ptr u8`; `p[0] << 8 | p[0] >> 8` (gives `$1212`, not `$3412`).
- **Wrong in 0.4.1 too, with the same cause:** `t = (b[1] as u16) << 2` gives 0; `t = (b[0] as u16) + (p[0] << 12)`.
- **Random expressions** (4,500, with pointers to the destination, against C#): 37 are wrong on the branch, 20 in 0.4.1.

A fix that was tried in a temporary worktree: `ReadsVar` is also true for a pointer read (`n is IndexExpr ix && IsPointerIndex(ix)`) when `v` or its storage has `AddressTaken`, or the storage has a fixed address. `ReadsVar` and `MayChange` (`CodeGen.Carry.cs:28`) are then no longer static. With it, all 4,500 expressions are right, and the whole suite passes (13,564) with no change to the benchmarks, the skill's outputs or the validation programs. It corrects the older forms as well.

Tests to add: the forms above with the pointer at the destination, seen failing first, and the listing of one form whose destination has no address taken, which keeps its code.

### 2. Suggestion: `w >>= 8` has no test of its reads

The roadmap names `w >>= 8` among the forms of the volatile shift. `VolatileByteShiftTests` has `t += X >> n` and the like, but no shift in place (`X >>= n`, `X <<= n`). The code is right: for 8, 9, 12 and 15, on a variable, an element, a struct field, a constant pointer and an ordinary pointer, both bytes are read once, low byte first. Add the two forms.

### 3. Suggestion: two reads through run-time pointers can come out of source order

With `p: ptr u16`, `t = p[1] + (p[i] >> 8)` reads `p[i]` before `p[1]`, and `b = (p[1] as u8) + (p[i] as u8)` reads the right side first. Spec 5 says that volatile reads happen in source order, and spec 4 counts memory behind a pointer as volatile. Declared variables, elements, fields and constant pointers keep the order. The shifts are the same on `main`, and each value is still read once, low byte first, so it is not this milestone's fault. Add it to the known limitations, with a question for the spec session: fix it, or say in spec 5 that the order between two ordinary pointers is not promised.

## What was checked

- **Tests on the branch:** 13,564 compiler tests passed (20 skipped). Not run in this review: `GROUSY_REAL`, and `GROUSY_TARGET` for the other platforms (the coding session reports 12,671 passed on each).
- **The volatile shift, beyond the branch's tests** (not in the repository): about 140 statements on 5 kinds of place with 6 pairs of values, with the reads in order. They include shifts in place, two volatile operands, `~`, masks, comparisons with 0 after `bit`, `return`, a `match` on the high byte, and a destination that is also an operand. Every value is right; the only wrong orders are those of finding 3. In a copy of an `inline fn`, `addr(v)` of a volatile word gives `lda v / lda v+1` and `lda v / bit v+1`.
- **Flags:** `bit` changes N, V and Z but not the carry or A, and no comparison after it used its flags.
- **E0963:** found in both orders of declaration, and against a library variable (`v: u16 @ $0315` beside `c64.irq_vector`). An array of one `u16` is left out, as spec 4 says.
- **E0964:** the check comes after the field's other errors, and the schema agrees.
- **`wide`:** the three functions are the spec's, and the tests hold spec 10's sizes and cycles exactly.
- **Provisional choices:** none marked. The three that `docs/status.md` describes agree with the spec: only volatile memory takes the new path of `w as u8`; two banks count for E0963; `data` is left out of it.
- **Method length:** `GenA` at 106 lines is listed with its reason.

## Done when

- [x] The volatile shift, in all the forms the roadmap names (`w >>= 8` without a test: finding 2)
- [x] Ordinary words keep their code, and the benchmarks do not move
- [x] `wide.inc24_fast`, `inc32_fast`, `add32_fast`, with tests at edge values and their listing; the skill names them and shows the copy loop
- [x] The overlap error, for each pair of types in either order, with the cases that are fine
- [x] The label format's error
- [x] The version is 0.4.5 in every place that `EditorTests` and `ReleaseTests` check; the release notes and the README are written
- [x] The validation programs give their known results
- [ ] Fit to release: finding 1

After the fix, the release commit need not be last in the history, but the README and the release notes must still be right. The fix needs no line there for the forms that 0.4.1 compiles correctly. The older ones (`t = (b[1] as u16) << 2` with `b` at `t`) could have one.
