# Review: V2 fixes 3 (`v2-fixes-3`)

Branch `v2-fixes-3` at `5985d91a`, from `main` at `9701c025`. Scope: roadmap "V2 fixes 3"; decision 2026-12-24, "V2's third gaps"; spec 6.1, 6.2 and 11.

Verdict: not ready

One must-fix item: wrong code. The new `a - b - 1` shape ends in an `sbc`, but the code generator can still take it for a sum that leaves the carry clear. The next add is then 1 too high, with no error in a release build. A one-line fix was tried and passes the whole suite. The rest of the roadmap's list is done, and no other wrong code was found.

## Findings

### 1. **Must fix**: after `a - b - 1`, the next add can start with the wrong carry

`src/Grousy.Compiler/Backend/CodeGen.Expressions.cs:308`, `CarryClearAfter`, with `WithoutOne` (`:394`).

`CarryClearAfter` says that a `Plus` whose operands cannot pass 255 ends with the carry clear, since its last instruction is an `adc`. `WithoutOne` now builds some `Plus` expressions as a subtract: `0 + (y - g - 1)` is `lda y` / `clc` / `sbc g`. That leaves the carry set when there is no borrow. The add after it leaves out its `clc` and adds 1 too much.

```grousy
var y: u8
var g: u8
var out: u8
inline fn f(n: u8) { out = n + (y - g - 1) + 1 }
fn go() { f(0) }
fn main() {
    y = 10
    g = 3
    go()
}
```

The right value is 7, which `main`'s compiler gives. On the branch:

- **Release build** (what is published): 8, with no message. The listing has `lda y` / `clc` / `sbc g` / `adc #$01`.
- **Debug build:** "Internal error (InvalidOperationException): CodeGen predicted the carry clear after 'adc', but the carry was last set by 'sbc'".

Two more forms were run in the release build:

- With no `inline fn`: `const Z: u8 = 0`, then `out = Z + (y - g - 1) + 1` gives 8, not 7.
- With a variable added last: `inline fn f(base: u8) { out = base + (y - g - 1) + g }`, called as `f(0)`, gives 10, not 9.

It needs a term that is known to be 0. The milestone's constant arguments make that easy to write by accident: a helper with an offset or a base, called with 0.

**Fix:** a `Plus` that `WithoutOne` turns into a subtract does not end with the carry clear. Tried in a temporary worktree:

```csharp
BinaryExpr { Op: TokenKind.Plus } b => MaxOf(b.Left) + MaxOf(b.Right) <= 255 && WithoutOne(b)?.Op != TokenKind.Minus,
```

The three programs are then right, and the whole suite passes with no expected value, benchmark or skill output changed. Add tests for the three forms, for every value of `y`. The random programs of `InlineConstantTests` have no `- 1` after a subtract, so they could not find this; add that shape, and `+ 1` after a sum, to their expressions.

### 2. **Suggestion**: `FoldShiftTests` puts the shift in the wrong place if the branch goes back

`src/Grousy.Compiler/Backend/Optimizer.Registers.cs`, `FoldShiftTests`: the items `a2, l2, a1, l1` are removed, then `code.Insert(k, ...)` puts the `asl` before the branch. When the branch's label is before the branch, `a2` and `l2` are before `k`, so after the removal `k` is one or two items too far and the `asl` goes in after the branch. The old code replaced the item at `k` before it removed anything, so it had no such case.

No program was found that reaches it. In a loop such as `while x >= 128 { x = x << 1 }` / `y = x << 1`, the loop's end label stands between the branch and the second `asl`, which stops the change. That is luck of the layout, not a rule. Add `p < k` to the conditions that skip the branch, or insert before removing.

### 3. **Suggestion**: a false internal error in debug builds (`main` has it too)

`src/Grousy.Compiler/Backend/CodeGen.Checks.cs`, `CheckCarryClear`: `out[k] = u + ((y & 1) << 7)`, with `u` a `u16`, stops a debug build with "CodeGen predicted the carry clear after 'asl', but the carry was last set by 'ror'". The shift by 7 is `lsr a` / `lda #$00` / `ror a`, whose carry is clear, so the prediction is right and the release build's code is right; only the check is too strict. It is not from this branch. Accept a `ror` right after `lda #$00`.

## What was checked

- **`dotnet test` on the branch:** 13,803 compiler tests passed, 20 skipped, none failed; 51 CPU tests passed. With `GROUSY_TARGET` set to `atari`, `apple2` and `nes`, without the C64, validation, skill and optimizer-time tests: 12,883 passed on each.
- **`GROUSY_REAL=1`:** 37 checks, selected by name, in one run: 36 passed. In `Stable_example_has_straight_edges_in_vice` VICE itself crashed three times (exit codes `0xC0000005` and `0xC0000374`, no screenshot), as `docs/status.md` describes. Run again alone, it passed.
- **Random programs of this review's own**, in a temporary worktree and not in the repository. They mix shifts and bit tests, `+ 1` and `- 1` sums, steps of 128, `inline fn`s with constant arguments, parameters `using X` and `using Y`, functions that keep a register, register loops, `match`, `break` and `continue`, records, pointers and a `volatile` variable. Each run is also compared with the plain code.
  - 1,250 programs against `main`'s compiler (1,077 of them compile), with the shapes of the two faults that the branch fixes left out. The only differences: finding 1 (3 programs), 5 programs that only `main` rejects (`p[i]` in a loop that holds Y; the branch leaves out the arm it is in, as spec 6.2 says), and one program that reads an ordinary variable beside a call that changes it, whose order spec 5 does not promise.
  - 260 programs (251 of them compile) with `inline fn`s and one-pass loops, and again with plain calls and bounds known only at run time. The only difference was finding 1.
- **The two faults in 0.4.5 that `docs/status.md` names** are fixed: the tests for them pass, and the 260 programs above contain both shapes.
- **Listings read against spec 11:** the bit reader (`lsr bits` / `bne` / ... / `bcc`, 14 bytes), `p += 128` and `-= 128` on a variable, a field, an element with a constant index and an `i16`, `return flag`, a `bool` from bit 0, the wait loop with the value in A and in X, and `play(addr(song), len(song))`.
- **`volatile` reads:** a condition with a constant part keeps the reads of a `volatile` variable, an element, a high byte, a constant pointer and a pointer to a record. Wait loops read the clock once for each test. The random programs read their `volatile` variable as often as `main`'s do.
- **E0193** is at the call, names the function and suggests `keeps X`. A `const fn` in the loop gets its own error, or none when it is in a local constant.
- **Provisional choices:** the branch marks none.
- **Results that moved:** the new `STICK_LOOP`, the Atari padding, the 95% bound for the Apple II at 50 Hz and the two known results have their reasons in `gaps.md`, `docs/status.md` and the test's comment. The 50 scripts behind the 95% bound were not run again.

## Done when

- [ ] Each item has its tests and matches its spec text: all but the carry after `a - b - 1` (finding 1).
- [x] A bit shifted out, tested by the carry; the bit reader is 14 bytes and 10 cycles.
- [x] A parameter `using X` or `using Y` stays in its register.
- [x] A constant argument of an `inline fn`.
- [ ] The small shapes: `a - b - 1` gives wrong code in one place (finding 1); the others are right.
- [x] E0193 names the function, at the call.
- [x] The skill has the new shapes.
- [x] The benchmark baseline did not move (1,254 bytes, 350,780 cycles); the skill's outputs are rewritten.
- [x] The validation programs give their known results, and those that follow their timing were looked at. With `GROUSY_REAL=1` too (one check only when run again, after VICE crashed).
