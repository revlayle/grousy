# Follow-up review: V2 fixes 4b (`v2-fixes-4b`)

Branch `v2-fixes-4b` at `d27c90d8`. Scope: the fix of `v2-fixes-4b.md`, finding 1 (decimal mode). The rest of the branch has not changed since that review.

Verdict: not ready

One must-fix item: one more pass takes a decimal sum for the binary one, and the branch's new knowledge reaches it in programs that `main`'s compiler builds correctly. The correction is one condition. Every program that finding 1 named is fixed.

`dotnet test` on the branch: 14,279 compiler tests passed, 20 skipped, none failed; 51 CPU tests passed. Also run, in a temporary worktree: 500 new seeds (7000 to 7499) of `DecimalModeTests.Random_programs_do_what_plain_code_does`, of which 4 failed (7039, 7104, 7144, 7447), all by finding 1 below. With that finding's condition added there, 1,500 seeds (7000 to 8499) passed, so the random programs show no other fault of this kind. The `GROUSY_REAL` checks and the runs with `GROUSY_TARGET` were not repeated.

## Findings

### 1. **Must fix**: the index of the next element is stepped with `inx` in decimal mode

`src/Grousy.Compiler/Backend/Optimizer.Index.cs:33`, `StepIndex`. It makes `lda i / clc / adc #1 / tax` an `inx` (or two, or `iny`) where the register is known to hold `i`, and does not look at `State.Decimal`. In decimal mode `adc #1` and `inx` give different values when the low digit is 9 or more.

```grousy
struct Spr { y: u8, tile: u8, attr: u8, x: u8 }
linear var list: [Spr; 16]
var b: u8
var i: u8
var far: [u8; 256]
fn main() {
    i = 3
    asm { sed }
    b = list[i].attr
    far[(i << 2) + 1] -= 5
    asm { cld }
}
```

On the C64, `main`'s compiler changes `far[$13]`, as plain code does ($0C + 1 in decimal). The branch's changes `far[$0D]`: X holds `i << 2` from the line before, and the index is `inx`.

The pass is older than this branch, and `far[i + 1]` straight after an access through `i` is `inx` on `main` too (seeds 7104 and 7447). But the values that the state now knows (`Computed`) bring it to sums that were an `adc` before, as here and in seed 7039 (a store in place of the `-=`), so it is a change of result by this branch, of the same kind as finding 1 of the first review.

Correction: `before[k] is not { Decimal: false } s` in place of `before[k] is not { } s`, as in `AddWithKnownCarry`. Tests: the program above, `far[i + 1]` after an access through `i`, and some of the four seeds.

### 2. **Suggestion**: a `clc` left out by a sum's largest binary value is needed in decimal mode

`src/Grousy.Compiler/Backend/CodeGen.Expressions.cs:306`, `CarryClearAfter`. Older than this branch, and the same on `main`.

```grousy
a = $79
c = $01
asm { sed }
b = (a & $7F) + $30 + c     // $11, not $10
asm { cld }
```

The binary sum of the first two is at most $AF, so no `clc` comes before `adc c`; the decimal one is $109 and leaves the carry set. The optimized-against-plain comparison cannot find it, since the code generator does it in both. With `MayBeDecimal` there now, the `Plus` case can be false where it is set, as `FlagsMatchA` is for Z.

## The earlier review's items

- **Finding 1 (must fix): fixed.** Its programs and the older fault with Z have tests in `DecimalModeTests`. What the fix does was read as well:
  - D is followed through `sed`, `cld`, `plp`, calls and labels where ways meet, and only ever becomes less certain there.
  - A handler: its `cld` is decided after its body is optimized, so an `adc` made from `x += 2` gets one, in a program that uses `bcd` too (checked in the listing).
  - A program whose only `sed` is the library's keeps every shape.
- **The loops with a constant step,** which the coding session found itself (a loop that could hang): right to leave out, and tested in both directions and for `for _`.
- **Finding 2 (suggestion):** not done, with the spec session as question 261 (c). Still not blocking.

## Provisional choices

- **Question 262** (which code may run in decimal mode): a reasonable rule, and cheap to widen, since it is one place (`MayLeaveDecimalOn`). Not blocking.
- **Questions 260 and 261:** as in the first review. Not blocking.

## Done when

- [x] V2's programs measured again first (as `docs/status.md` reports).
- [x] Each shape of the list is in the listing tests.
- [ ] Each shape gives the results of plain code: not yet in decimal mode (finding 1).
- [x] The conditions of "used where it is" have tests that fail without them.
- [x] The benchmark baseline and the skill's outputs are rewritten; the fix moved neither.
- [x] Functions of `examples/` and `validation/` that got longer have their reason in `docs/status.md`.
- [x] The validation programs give their known results in `dotnet test`. With `GROUSY_REAL=1`: as `docs/status.md` reports from before the fix, not repeated here.
