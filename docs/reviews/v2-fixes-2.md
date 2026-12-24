# Review: V2 fixes 2 (`v2-fixes-2`)

Branch `v2-fixes-2` at `c8aa7e2b`, from `main` at `4e4a737b`. Scope: roadmap "V2 fixes 2"; decision 2026-12-23, "V2's second gaps"; spec 3.4, 6.2, 10, 10.1, 11, 12.2 and 13.

Verdict: not ready

Two must-fix items. The first is wrong code: a routine that takes the carry as a fixed input can be called with the wrong carry, and `c64.get_cursor()` is one. A three-line fix was tried and passes the whole suite. The second is small: the report can name a loop that is not an innermost one. The rest of the roadmap's list is done, and no other wrong code was found.

## Findings

### 1. **Must fix**: the carry that a routine takes as a fixed input can be wrong

`src/Grousy.Compiler/Backend/Optimizer.Registers.cs`: `FlagsLiveAfter` and `RemoveCompare`.

`fn get_cursor(true using carry) -> u16 using XY @ $FFF0` needs a `sec` right before its `jsr` (spec 6.6; `CodeGen.Calls.cs` emits it). Two of the new removals together lose it:

1. After `cmp #0` the carry is known to be set, so the `sec` goes.
2. `RemoveCompare` then asks if the carry of the `cmp #0` is needed. `FlagsLiveAfter` says no, because a `jsr` writes the carry in the instruction table, and because `EntersFunction` counts a `jmp` to a routine as an end. Neither knows of the fixed input. So the `cmp #0` goes too, and nothing sets the carry.

```grousy
import c64
var key: u8 = 4
var at: u16
var a: [u8; 9]
fn go(k: u8) {
    match (k + 4) & 3 {
        0 => { at = c64.get_cursor() }
        1 => { at = 1 }
        _ => { at = 2 }
    }
}
fn main() {
    c64.cursor(5, 7)
    for i in 0..9 { a[i] = i }
    go(key)
}
```

`grousy run --target c64 plot.grousy --dump at` gives `$0705` with `main`'s compiler (row 5, column 7) and `$0709` on the branch. The listing has `beq go.case1` and then `jsr $FFF0` with no `sec`. With the carry clear, PLOT sets the cursor from X and Y instead of reading it, so the program also moves the cursor.

The same happens with a `jmp` to a routine that never returns, and with a call in a register loop. Both were run in the emulator with a trap that reads the carry: it is set on `main` and clear on the branch.

- `fn die(true using carry) -> never @ $C000`, with `for i in 5..=0 step -1 using X { if i == 0 { die() } ... }`
- `fn plot(true using carry) -> u8 using A @ $C003 keeps X, Y`, in the same loop

**Fix:** the carry is read at such a call. Tried in a temporary worktree, in `FlagsLiveAfter` after the test of `reads`:

```csharp
if (flags.HasFlag(CpuState.C) && i is { Mnemonic: Jsr or Mnemonic.Jmp, Mode: Absolute, Operand: AddrOperand }) return true;
```

The program above and both loops are then right, and the whole suite passes with no expected value, benchmark or skill output changed. Add tests that read the carry at the routine, for the three forms above. The random programs of `KeptPastBranchTests` call no routine with a fixed input, so they could not find this.

### 2. **Must fix**: the report names an outer loop when the inner one ends in a `jmp`

`src/Grousy.Compiler/GrousyCompiler.Report.cs`, `LoopsAcrossPages`; `BranchTarget` in `src/Grousy.Compiler/Backend/Assembler.Layout.cs`.

Spec 13: "each innermost loop whose branch back crosses a page". The method's comment says that a loop is "the code from a branch's or `jmp`'s target to the branch", but `BranchTarget` is set for branches only, so a loop that a `jmp` closes is not seen, and the loop around it counts as innermost.

```grousy
var a: [u8; 200]
var x: u8
var y: u8
const fn pad(n: int) { for _ in 0..n { emit { nop } } }
fn main() {
    asm { pad(210) }
    while true {
        y = 0
        while true {
            y += 1
            if y == 9 { break }
            a[y] = y
        }
        x += 1
        if x == 5 { break }
    }
}
```

The report says `main, line 15: $090F to $08F6`, the outer loop. The inner loop is `$08FA` to the `jmp` at `$0906`; a `jmp` takes no cycle more across a page, so the report should name nothing here. A `while true` with a `break` in the middle is a usual form. The fix is to count a `jmp` back when looking for an inner loop, and still report only branches. Add this program as a test.

## Provisional choices (question 255)

None is costly to undo, and none blocks. (a) to (d) agree with what the listings show. (e) follows from spec 6.2's text for `volatile` but is new for the index, so the guide should say it.

## What was checked

- **Tests on the branch:** 13,502 compiler tests passed (20 skipped) and 51 CPU tests. With `GROUSY_TARGET` set to `atari`, `apple2` and `nes`, without the C64 and validation tests: 12,662 passed on each.
- **`GROUSY_REAL=1`:** the 29 tests selected by name (the games in VICE, Altirra, AppleWin and Mesen, and the emulator skill's) all passed in one run. The VICE crash that `docs/status.md` describes did not come back. `examples/atari/vbi.grousy` was not run again in Altirra; its source, listing and tests were read.
- **The optimizer:** 12,300 random programs (compares, branches, loops, `match`, words, fields, table indexes, calls, fills) end with the same globals as the unoptimized code. None of them calls a routine with a fixed input.
- **The carry with elements and fields:** 1,355 random programs against the same statements written `x = x + y`, including fixed addresses that overlap. 826 of them had no compare left. All agree.
- **Moved bits of a word and a byte:** 2,520 combinations of target, operands and count against the sum of the two shifts. 40 differ. Those looked at all move `f1` into `f2`, two words at fixed addresses that share a byte, and use the general code: the limitation already in `docs/status.md`.
- **Inlined pointers:** 1,200 random helpers, inline against called, on arrays, zero page, structs, constant addresses across a page, a pointer known only at run time, and one variable for two parameters. All agree.
- **Read in the listing:** constant pointers that wrap at `$FFFF`, `addr(x)` plus and minus a constant, `inc` and `dec` at known addresses, a volatile 16-bit element (still an add), a signed `>> 7` (not taken as moved bits).

## Done when

- [ ] Each item has its tests and matches its spec text: all but findings 1 and 2.
  - [x] `set_vbi_fast`, `set_vbi_immediate_fast`, `vbi_end`, `vbi_next`, and the example with no `asm`
  - [x] `c64.irq_vector`, used by `basic_split`
  - [x] `text_digits(SCREEN_CODES = true)`, for `text`, `wide`, `bcd` and `float`
  - [x] The skill's list
  - [x] The Atari harness: `DL_JMP`, `WSYNC`, `NMIST`
  - [x] A constant pointer plus a constant; `inc` and `dec` at a known address
  - [x] The carry with elements and fields; moved bits of a word and a byte
  - [x] A fill's value loaded once; `mem.fill` in plain Grousy
  - [ ] A and the carry past a branch: one mechanism, as asked, but finding 1
  - [x] An index straight into X or Y; no `jmp` to the next function, with the profile's calls right; a result in A before a routine that never returns
  - [ ] The report's loops across pages, also in `--json`: finding 2
  - [x] An `inline fn` that uses the variable behind its pointer; the helpers' numbers are in `docs/status.md`
- [x] The benchmark baseline (unchanged: 1,254 bytes, 350,780 cycles) and the skill's outputs go with the changes that move them.
- [x] The validation programs give their known results, with `GROUSY_REAL=1` too; those that follow their timing were looked at (`gaps.md`).
- [x] The new example runs in Altirra (from `docs/status.md`).
