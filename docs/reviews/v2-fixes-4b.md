# Review: V2 fixes 4b (`v2-fixes-4b`)

Branch `v2-fixes-4b` at `aad2e044`, from `main` at `3d99177e`. Scope: roadmap "V2 fixes 4b: code shapes"; decision 2026-12-24 "V2 fixes 4 closed"; spec 5.1, 6.2, 8.2 and the rows of 11 marked "From V2 fixes 4". No earlier review of this branch.

Verdict: not ready

One must-fix item: arithmetic in decimal mode gives wrong values, in programs that `main`'s compiler builds correctly. The rest of the list is done and no other wrong code was found.

`dotnet test` on the branch: 14,226 compiler tests passed, 20 skipped, none failed; 51 CPU tests passed. Also run, in a temporary worktree: 500 new seeds (5000 to 5499) of each of the two random tests, `KnownAgainTests` and `InlineVariableTests`, all passed; and about 40 small programs for this review, those with a wrong result compared with `main`'s compiler. The `GROUSY_REAL` checks and the runs with `GROUSY_TARGET` were not repeated.

## Findings

### 1. **Must fix**: known sums and known carries are wrong in decimal mode

`src/Grousy.Compiler/Backend/Optimizer.Known.cs`: `ComputedInA` (line 35), `AddWithKnownCarry` (147), `AddWhereLoadedNext` (204).

The new code takes every `adc` and `sbc` for a binary one. Spec 6.3 names an `asm` block with `sed` as a way for `main` to be in decimal mode, and the optimizer's state does not have the D flag. Each program below is right with `main`'s compiler and wrong with the branch's (C64). `a`, `b` and `c` are `u8` globals.

**A decimal sum is taken for the binary one after `cld`** (`ComputedInA`, then `ReuseComputedValue`):

```grousy
a = $19
asm {
    sed
    lda a
    clc
    adc #1
    sta b
    cld
}
c = a + 1        // $20, not $1A
```

The code for the last line is only `sta c`. The same with `sec` / `sbc #$0A` and `c = a - 10` ($09, not $0F). It also happens without arithmetic in assembly: `asm { sed }`, `b = a + 1`, `asm { cld }`, `c = a + 1`.

**`adc #n-1` with the carry set is not `adc #n`** (`AddWithKnownCarry`), since n-1 need not be a decimal number:

```grousy
a = $19
asm { sed }
if a >= 4 { b = a + 16 }      // adc #$0F: $2F, not $29
asm { cld }
```

The function with the add need not have the `sed`: with `on()` and `off()` as `asm fn`s that hold `sed` and `cld`, and the `if` in a function of its own called between them, the result is $2F too. So looking for `sed` in the function being compiled is not enough.

**`x += 2` changes its meaning** (`AddWhereLoadedNext`): `a = $18`, `asm { sed }`, `a += 2`, `b = a`, `asm { cld }` gives $20; with two `inc`s it was $1A, and it still is where `a` is not loaded next.

The three changes need decimal mode to be known off. One way that costs normal programs nothing: leave them out in a program where some assembly of its own has a `sed` (the library's `bcd` always leaves decimal mode off, spec 10.1, and its own routines must still be safe from the first case). Another is to follow D in the state, where a function's entry and a call leave it unknown if the program has such a `sed`. Tests: the programs above, compared with their values in decimal; the harness's comparison with plain code finds the first two kinds as well.

**Near it, and older than this branch:** after a decimal `adc` the NMOS 6502's Z is that of the binary sum, and the optimizer trusts it for the value stored. `a = $99`, then `sed` / `lda a` / `clc` / `adc #1` / `sta b` / `cld` in an `asm` block, then `if b == 0`, takes the wrong way, on `main` too. If D is followed in the state, the same condition on `SetFlagsOf` and `Flags` corrects it.

### 2. **Suggestion**: an argument used where it is can stop a program from building

`src/Grousy.Compiler/Backend/CodeGen.KnownPointers.cs:43`, `variable.Dereferenced |= p.Dereferenced` (question 261 (c)).

Four global pointers, each given to the same `inline fn`, with 4 bytes of zero page:

```grousy
var q0: ptr u8            // q1 to q3 the same
var out: u8
inline fn f(p: ptr u8) { out += p[0] }
fn main() {
    q0 = addr(out)
    f(q0)
    // q1 to q3 the same
}
```

> Zero page is full: '@ zp' variables, dereferenced pointers and zero-page assembly operands need 8 bytes, 4 are free. Users: q0 (2), q1 (2), q2 (2), q3 (2). Remove '@ zp' from some of them

`main` builds it, with each call in one function or in four. The message does not help either: nothing here is `@ zp`, and the source never reads through `q0` by name. The spec's text gives this result, and the question is with the spec session, so it does not block. The better result is to copy, as before, when the pointers do not fit: the shape is an improvement, not something a program should fail for. If it stays, the message should name the `inline fn` and say how to get the copy.

## Provisional choices

- **Question 260** (a variable of a bank or an overlay is copied): right, and needed for correct code. It has a test on the NES. Not blocking.
- **Question 261 (a)** (a branch by a known carry), **(b)** (a loop that ends on the carry) and **(d)** (a `main` with a `return` is called): cheap to change, and each does what the source says. Not blocking.
- **Question 261 (c):** finding 2. Not blocking, since a fallback can be added at any time.

## Checked, with no finding

- **Loops with a constant step:** the values of `ConstantStepTests` against C#'s, the edges of `StepBetweenConstants` read (the value after the last at 0, below 0, past 255, and one pass only).
- **Arguments used where they are:** a `u16` result assigned to the argument itself, an early `return` in such a function, an element and a field that the body writes through a variable index, two names at one fixed address, a function called with `jsr` in assembly, a loop counter in X beside a parameter `using X` or `using Y`, and register parameters handed on.
- **An address plus a constant:** offsets above 255 in a long array and in `data`, tables of `u16` and of structs, inside and outside an `inline fn`.
- **Several parts, compares turned round, jumps with known flags, `main` after the startup code:** the listings match spec 11.
- **Simplicity:** `Optimizer.Known.cs` replaces `KeepComputedIndex` with something more general, and nothing is left over from it. `Optimizer.Step` at 118 lines is listed in `docs/status.md`.

## Done when

- [x] V2's programs measured again first (reported in `docs/status.md`; they are private, so not checked here).
- [x] Each shape of the list is in the listing tests.
- [ ] Each shape gives the results of plain code: not in decimal mode (finding 1).
- [x] The conditions of "used where it is" have tests that fail without them: by name, through a pointer, in a function it calls, `volatile`. Random helpers are compared with the called form.
- [x] The benchmark baseline (1,254 to 1,252 bytes, 350,780 to 350,280 cycles) and the skill's outputs are rewritten.
- [x] Functions of `examples/` and `validation/` that got longer have their reason in `docs/status.md` (four, all of Galaxy Stars).
- [x] The validation programs give their known results in `dotnet test`. With `GROUSY_REAL=1`: as `docs/status.md` reports, not repeated here.
