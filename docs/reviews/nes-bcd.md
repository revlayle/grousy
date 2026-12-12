# Review: NES `bcd` performance (`nes-bcd`)

Branch `nes-bcd` (`cfa750b`, `164d70d`) against `main` at `18ff491`. Roadmap "NES `bcd` performance" (decision 2026-12-07).

Verdict: ready

The new `lib/nes/bcd.grousy` is correct on every valid input, and every routine that used the old shared step is faster. `dotnet test` on the branch: 12,448 passed, 19 skipped, 0 failed (the status gives the same numbers). Only the NES module, its tests, the skill and the status changed, so the other machines' `bcd` and the benchmarks are unchanged (`BenchmarkTests` and `SkillTests` pass). One suggestion, about the hand-off to the spec session.

## What was checked

- **Each routine's arithmetic, by hand.** `DEC[j]` is `(j + 99) % 100` in packed decimal, so `DEC+1,x` = x % 100, `DEC+2,x` = (x + 1) % 100 and `DEC,x` = (x - 1) % 100, for x from 0 to 199 (x + 1 up to 200, the table's last entry).
  - `add`: 99 + 99 + 1 = 199 is the largest index. `cmp #100` sets the carry for the next byte. `lda`, `sta`, `iny` and `dec wn` leave C alone.
  - `sub`: `sbc` gives -100 to 99. With a borrow the byte in A is 156-255, `adc #100` (C clear) brings it back to 0-99 and sets C, and `clc` puts the borrow back.
  - `add_byte`, `sub_byte`, `inc` and `dec`: they pass the carry or borrow on (`cpx #99` / `cpx #0` on the binary value) and stop at n bytes.
  - `double_add`: `lsr a` moves the bit into C, and `rol a` on a binary value of at most 99 gives at most 199.
- **Tables only when used.** A NES program that calls only `bcd.less` gets neither table; one that calls `bcd.inc` gets both (`bcd.BIN`, `bcd.DEC` in the listing). This matches `An_unused_bcd_module_adds_no_bytes`.
- **Tests.** There is a new test on every target: `add_byte` and `sub_byte` for every pair of two-digit numbers, with the carry or borrow going on through a second byte and wrapping, and `inc` and `dec` on all 10,000 two-byte values. The existing tests against C# and against the C64's decimal mode (every pair with and without a carry in, edge values for 1-4 bytes, `double_add` on every 2-byte value) also pass.
- **Provisional question 229.**
  - (b) "Every pair of byte values" is read as every pair of packed decimal bytes. Accepted: bytes with a digit above 9 are not counters, the old NES steps did not match decimal mode on them either, and changing this later means one more test.
  - (c) The tables cost 355 bytes of ROM. That is for the spec session. It is not costly to undo, and Galaxy Stars' NES fixed bank, the next user (14,722 of 16,368 when last measured, `validation/all/galaxy-stars/gaps.md`), has room for it.
  - Neither part needs to be blocking.

## Findings

1. **Suggestion.** `docs/status.md`, question 229(a), gives the spec session only the new figures. The guide's text that this branch made wrong goes beyond the figures in the table:
   - `docs/guide/05-library.md:61` says the NES `bcd` works "in binary with a correction for each digit". It now goes through tables.
   - Line 77 says "an add is a few hundred cycles". It is now 175-179 for 3 bytes.
   - Nothing in the guide gives the tables' 355 bytes of ROM, which a NES program now pays once.

   List these sentences in 229(a) so the spec session's update of 5.5 covers them, as `nes.md` in the skill already does.

## Done when

- [x] Every `bcd` routine on the NES is faster than before. For a 3-byte counter (before -> after):

  | Routine | Before | After |
  |---|---|---|
  | `add` | 267-303 | 175-179 |
  | `sub` | 228-264 | 179-187 |
  | `add_byte` | 91-303 | 59-145 |
  | `sub_byte` | 78-264 | 61-146 |
  | `inc` | 93-290 | 45-132 |
  | `dec` | 80-251 | 45-127 |
  | `double_add` | 165-171 | 147-153 |
  | `wide.dec32` | 9,781-10,007 | 8,757-8,958 |

  `float.dec` below 65536 went from up to 10,532 to up to 9,914. `less`, `equal`, `is_zero`, `clear`, `digits` and `text` did not use the step and are unchanged. The figures are in the commit message. The guide is the spec session's, so they are handed to it (question 229(a)), and the skill has them.
- [x] The results are unchanged on every input the tests cover. The tests pass on all four targets, including the new test over every pair.
- [x] The other machines' `bcd` and the benchmarks are unchanged. Only `src/lib/nes/bcd.grousy` changed in the library, and `BenchmarkTests` passes.
- [x] There are tests over every pair (read as every packed decimal pair, 229(b)) and against C# and the C64's decimal mode, on all four machines.
- [ ] The NES column of guide 5.5 is measured again. The figures are measured and given in 229(a). Writing them into the guide is the spec session's work.
