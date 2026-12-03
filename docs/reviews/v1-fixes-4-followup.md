# Review: V1 fixes 4, follow-up

Branch `v1-fixes-4` (head `0dab859`; review fixes in `1d84e80`, after `main` merged in), reviewed 2026-12-03.

Verdict: ready

The earlier review's must-fix (the sprite page's wrong cost claim) is fixed, and its suggestion (the kept
index's carry) is done. No new findings.

`dotnet test` in `../6502-language-dev` at `0dab859`: 12,259 passed, 12 skipped (`TERN_COMPARE` and the
`TERN_REAL` checks), 0 failed; 50 CPU tests passed.

## Earlier review's findings

1. **Must fix, fixed.** `.claude/skills/tern/sprite.md:166-174` now says `(addr(ship_shape) as u16 >> 6) as u8`
   is worked out at run time (six `lsr`/`ror` pairs, 34 bytes, about 80 cycles: 17 for the loads and stores
   plus 60 for the shifts, so 77) and shows the constant form. Checked: `const SHIP_AT: u16 = $2000`,
   `data ship_shape: [u8; 64] @ SHIP_AT = ...`, `pointer0 = (SHIP_AT >> 6) as u8` compiles (C64) to
   `lda #$80 / sta pointer0`, with the table at `$2000`, which is in the VIC's first 16 KB and outside the
   character ROM's `$1000`-`$1FFF`.
2. **Suggestion, done.** `src/Tern.Compiler/Backend/Optimizer.Index.cs:97-105`: an `adc`/`sbc #k` is now a step
   only after `clc`, `sec`, an accumulator shift or an earlier `adc`/`sbc` in the same sequence; an `adc` before
   that falls to the `tax`/`tay` check and ends the match (`return null`), so such a sequence is never kept.
   No generated code changed (benchmarks and listing tests unchanged), so no test can show the difference;
   the status says so. Acceptable for a hardening change.

## Findings

None.

## Done when

- [x] A byte added within a longer 16-bit sum (earlier review).
- [x] 16-bit shifts by 15 (earlier review).
- [x] A 16-bit store of an expression that reads the place (earlier review).
- [x] An indexed place's index kept across statements (earlier review; carry rule tightened).
- [x] The skill's sprite page shows a sprite pointer from a `data` table's address: now with its run-time
      cost and a constant alternative, checked in the listing.
- [x] `bars` without jagged edges (earlier review).
- [x] `rainbow`'s band ends cleanly (earlier review).
- [x] Benchmark baseline: unchanged.
- [x] The nine programs pass in the test suite's emulator with their numbers recorded (earlier review).
- [x] On all four targets (`TERN_TARGET`), per the status.
