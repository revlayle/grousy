# Review: V1 fixes 4, code from the hardware programs

Branch `v1-fixes-4` (10 commits from `main` at `3670a83`, head `f2f98a2`), reviewed 2026-12-03.

Verdict: not ready

The four code shapes are correct in every case tried, match their spec 11 rows (or are shorter), and are well
tested; `bars` and `rainbow` look right in their new shots. One must-fix: the skill's new sprite-pointer
paragraph says the compiler folds the expression to a constant, and it does not: it is 34 bytes of shifts
at run time. The skill teaches costs, so a wrong cost claim there is a bug in the deliverable. A prose fix.

`dotnet test` in `../6502-language-dev` at `f2f98a2`: 12,259 passed, 12 skipped (`TERN_COMPARE` and the
`TERN_REAL` checks), 0 failed. `TERN_REAL` was not rerun here; the status reports all shots match except
smashy smashy's Altirra scoring page (1.22%), which fails the same way with `main`'s compiler.

## Findings

### 1. Must fix: the sprite page says `(addr(t) as u16 >> 6) as u8` is worked out at compile time; it is not

`.claude/skills/tern/sprite.md:169`: "the compiler works the whole expression out to a constant". It does not:

```tern
data ship_shape: [u8; 64] @ align(64) = repeat(1, 64)
var pointer0: u8 @ $07F8
fn main() { pointer0 = (addr(ship_shape) as u16 >> 6) as u8 }
```

compiles (C64) to `lda #ship_shape.lo / sta _t0 / lda #ship_shape.hi / sta _t0+1`, then six
`lsr _t0+1 / ror _t0` pairs, then `lda _t0 / sta pointer0`: 34 bytes and about 80 cycles, with a two-byte
temporary. The value is right (`$21` for `$0840`). It is not a constant either: `const P: u8 =
(addr(ship_shape) as u16 >> 6) as u8` gives "The value of 'P' is not known at compile time".

Fix: say what it costs (worked out at run time, a shift loop unrolled, fine once at start-up, not in a
frame loop), or show a cheaper spelling if there is one. Making the compiler fold `addr()` arithmetic into
a link-time constant would be a language/compiler change and a question for the spec session, not this fix.
The rest of the paragraph is right: `addr(ship_shape) >> 6` gives "Only numbers can be shifted", and
`@ align(64)` places the table on a 64-byte boundary (6 bytes of padding in the test above).

### 2. Suggestion: `KeepComputedIndex` accepts an `adc`/`sbc` whose carry comes from before the sequence

`src/Tern.Compiler/Backend/Optimizer.Index.cs:100`: a step `adc #k` or `sbc #k` is accepted whether or not a
`clc`/`sec` comes before it within the sequence. Two equal sequences such as `lda i / adc #1 / tay` then compute
different indexes if the carry differs on entry, and the second would be removed. The code generator seems to
emit such a sequence only where the carry is known (so both copies see the same carry), and no failing case was
found, but the pass's correctness then rests on that. Cheap hardening: accept `adc`/`sbc` only after a `clc`/`sec`
in the same sequence (or after `asl`/`lsr` that the sequence itself ran, if that is wanted, by tracking the
carry within the sequence).

## Checked, no finding

- **`>> 15` / `<< 15`** (`CodeGen.Shifts.cs`): the spec row's shape exactly; signed `>> 15` keeps the `>> 8`
  row; the destination as the source works (the kept byte is loaded before either store). Tests cover all
  65,536 inputs for both shifts.
- **A byte term within a 16-bit sum** (`CodeGen.Sums.cs`): checked by hand against Python: `a[i] + b[j]`,
  `b[j] + a[i]`, `a[i] - b[j]`, `a[2] - ((b[j] ^ 1) as u16)`, `(w << 1) + (a[3] >> 15) + b[1]`,
  `a[j] + (w >> 12)`, `(w ^ $FF) - (a[j] >> 8)`, `b[0] + (a[j] >> 15)`, all right, with carries and
  borrows. `(t << 1) + (t >> 15) + p[2]` (the term reads the destination) keeps the term in A across
  `asl t / rol t+1` and adds `p[2]` from `(p),y`. Call order (`t = g() + f()` with `g` a `u8` call on the
  left) and volatile reads stay in source order (spec 5). The `bcc + / inc d+1` ending differs from the row's
  `lda / adc #0 / sta` but is shorter in bytes and cycles (rule 4); a volatile destination gets the row's form.
- **Byte-wise stores** (`CodeGen.Stores.cs`): constant indexes into split and linear `u16` arrays, split and
  linear struct fields, `$FFFF - l[3]` (the place as the subtrahend) all right; a `using X` loop variable as an
  operand falls back to the temporary, correctly. The volatile place keeps both reads before both writes
  (bus-log test).
- **Kept index** (`Optimizer.Index.cs`): a write to the index through a pointer (`p = addr(i)`), and a write to
  another variable at the index's fixed address, both make the index be worked out again (right results).
  Labels, calls, `asm` and writes to the register or its source end the kept index.
- **`bars`**: the VICE shot has straight bar edges on every line; the test checks the interrupt lines are
  `top + 8k` and never `(line & 7) == 3`. **`rainbow`**: the Altirra shot shows the band ending on a clean
  black line.
- No method over 100 lines added; new files are small partial-class files.

## Done when

- [x] A byte added within a longer 16-bit sum: shape, tests (`(p),y`, `abs,x`, zero page, a call, `+`/`-`,
      carries and borrows against C#), listing test.
- [x] 16-bit shifts by 15: shape, all 65,536 inputs, edges, signed `>> 15`, destination = source, as an
      operand, listing test.
- [x] A 16-bit store of an expression that reads the place: split, linear, struct fields, pointer target, a
      carry, the read-the-low-byte case keeps the temporary, a volatile place (bus log), listing test.
- [x] An indexed place's index kept across statements: two and three fields, a call, `asm`, a change to `i`,
      values that need the register, a loop; listing test.
- [ ] The skill's sprite page shows a sprite pointer from a `data` table's address: shown, but its cost claim
      is wrong (finding 1).
- [x] `bars` without jagged edges: program, `expected/`, VICE shot and README rewritten.
- [x] `rainbow`'s band ends cleanly: program, `expected/`, Altirra shot rewritten.
- [x] Benchmark baseline: no benchmark changed (1,254 bytes, 350,780 cycles), so nothing to rewrite.
- [x] The nine programs pass in the test suite's emulator with their new numbers recorded (picture,
      valley, bars, rainbow READMEs and `gaps.md`; batch 6 unchanged in size).
- [x] On all four targets (`TERN_TARGET`), per the status; the C64-trait volatile test excepted, as usual.
