# Review: V2 fixes 1 (`v2-fixes-1`)

Branch `v2-fixes-1` at `d196efb4`, from `main` at `cf74a3bb`. Scope: roadmap "V2 fixes 1"; decision 2026-12-23, "V2's first gaps"; spec 6.5, 6.6, 10.1, 11 and 13.

Verdict: not ready

One must-fix: a read through a constant pointer is no longer volatile, against spec 4, so a loop that waits for a byte can run forever where `main`'s compiler gave a working program. The fix is small. Everything else on the roadmap's list is done, and no other wrong code was found apart from the overlapping-address case in finding 2.

## Findings

### 1. **Must fix**: memory read through a constant pointer is treated as ordinary memory

`src/Grousy.Compiler/Semantics/Lowering.cs:92` (`AtConstantAddress`), `src/Grousy.Compiler/Semantics/Symbols.cs:280` (`IsVolatile`), `src/Grousy.Compiler/Semantics/Checker.TypeRules.cs:455`.

Spec 4 lists what is volatile, and the list includes memory that "is read or written through a pointer, since the compiler cannot know where a pointer points". The new spec 11 row changes how `P[i]` is addressed (`lda $0400,x`, no copy of the pointer in zero page); it does not take `P[i]` off that list. As built, `P[i]` becomes an ordinary array, and the optimizer keeps its bytes in registers. The failing case:

```grousy
import c64
const P: ptr u8 = $C000
var flag: u8 @ $C000
interrupt fn h() { flag = 1 }
fn main() {
    c64.interrupts_off()
    c64.kernal_off()
    c64.set_irq(addr(h))
    P[0] = 0
    c64.interrupts_on()
    P[0] = 0
    while P[0] == 0 { }
}
```

`grousy run --target c64 --irq 5000`: `main`'s compiler returns after the first interrupt. The branch compiles the loop to `beq` to itself, with no load, and never returns. There is no message. The same happens when the handler writes the byte:

- through a declared array over the address (`area[16] = 1` or `area[i] = 1`, `area` at `$BFF0`),
- through a pointer variable (`hp[0] = 1`),
- in assembly (`asm { inc $C000 }`).

All of these return on `main`. `MarkGlobalsUsedFromTwoRoots` protects only two constant pointers, so question 254 (d)'s "when main and a handler both reach the bytes" is true for that case alone.

A smaller effect of the same cause: `a = P[0]` then `b = P[0]` reads `$C000` once; spec 4 says twice.

**Fix:** make a constant place volatile always. Tried in a temporary worktree by adding `s.IsConstantPlace ||` to `VariableSymbol.IsVolatile`: the three forms tried (array, pointer variable, assembly) return again, and the shape, benchmark, skill, pointer and validation tests all pass with no expected value changed. The special case at `Checker.TypeRules.cs:455-458` is then not needed. Add tests for a handler that writes through a declared variable, a pointer variable and assembly, and for two reads in a row. Question 254 (d) then goes away. If the spec session later wants these reads to be cached, that is a change to spec 4.

### 2. **Suggestion**: bits moved between words that overlap by one byte

`src/Grousy.Compiler/Backend/CodeGen.Bits.cs:156` (`MovedBits16`) compares operands to find what a store overwrites, so it does not see two variables at overlapping fixed addresses, which spec 4 allows. With `x: u16 @ $C200` = `$17E9` and `y: u16 @ $C201` = `$9617`, `x = y >> 3 | x << 13` gives `$32D2`; `main` gives the right `$32C2`. The other shapes call `ReadsVar`, which now does see such an overlap; the same check here (fall back when an operand overlaps `d` and is not `d`) is one line.

It is a suggestion because the general 16-bit code is not safe for such words on `main` either (`y = x + 5` is wrong before and after this branch), and the new `Overlap` rule moves some results both ways (`x = y + ((z.lo as u16) << 8)` is now right, `y = (x ^ z) & 12345 ^ z` is now wrong). If words that overlap by one byte are not worth supporting, add a line to Known limitations instead.

### 3. **Suggestion**: the example has a red strip at the top

`examples/c64/basic_split.grousy:16`: with `TOP = 20`, the lines above 20 are still red from the frame before, and VICE's normal picture shows a few of them, with the change of color partway along a line. The header says the border is blue at the top. A line above the visible picture (for example `TOP = 0`) makes the picture match the text.

## What was checked

- **Tests:** `dotnet test` on the branch: 13,306 compiler tests passed, 20 skipped, none failed. With `GROUSY_TARGET` set to `atari`, `apple2` and `nes`, without the C64 and validation tests: 12,505 passed on each, 3 skipped. `GROUSY_REAL=1` was not run here; the branch's status records it.
- **Old compiler against new:** random programs, compiled and run by `main`'s compiler and by the branch's, with memory compared. 509 programs of 12 functions each ran, with no difference. They mix the new shapes (bits moved by every count, bitwise trees, terms with a low byte of 0, the carry test and its chain, next elements, constant pointers, signed compares with constants) over globals, locals, fields, halves, byte and word arrays, and fixed addresses that do not overlap. With overlapping words, finding 2.
- **Code shapes** against spec 11, from listings: the 32-bit chain is one `clc` and four `adc`; `inx` and `iny` twice for `+ 2`; `lda $0400,x`-style access with no zero page; `eor #$80` / `cmp`; the terms by 8 and by 10; the rotates in place; the four-operator tree; `jmp` for last calls in both branches of an `if` and for `return f(x)`.
- **`-> never`:** arguments and globals stored before the call are kept; calls in a `using X` loop, in a function that keeps X and in both kinds of handler exit; each error, its text and its place; `never` as an ordinary name; a missing `return` accepted; the unreachable warning.
- **Evaluation order:** calls inside the terms of the new 16-bit shapes still run left to right.
- **The example in VICE** (`x64sc`, warp): the border splits at line 150, `READY.` is printed, and the cursor is on in one screenshot and off in another.

## Provisional choices (question 254)

- (a) `inline asm fn ... -> never` is an error: sensible, cheap to change. Not blocking.
- (b) More functions keep their `jsr`: the safe direction. Not blocking.
- (c) Bits moved by 3 to 5 into a third byte: within the row's "not longer or slower". Not blocking.
- (d) Constant pointers as declared arrays for `volatile`: against spec 4. Finding 1; no spec decision is needed to fix it.

## Notes

- The eight `nop`s in `examples/smashy-smashy/src/apple2/title.grousy` keep a timing loop in one page. They work, and the suite fails if the loop moves, but any change of code before it may need them adjusted again.
- Between "An i8 compared with a constant" and "A call in last place", some commits fail the paddle loop's tests, as the status says. This matters only for a bisect.

## Done when

- [ ] Each item has its tests and matches its spec text: all but the constant pointer (finding 1).
- [x] The benchmark baseline and the skill's outputs are rewritten with the changes that move them (the benchmarks did not move; `BenchmarkTests` and `SkillTests` pass).
- [x] The validation programs give their known results; the ones that depend on timing were looked at and the reasons recorded. With `GROUSY_REAL=1`: by the coding session, not repeated here.
- [x] The new example runs in VICE with BASIC's cursor blinking (finding 3 is about its top lines).
- [ ] After the merge: V2's C64 programs measured again, and the guide updated by the spec session.
