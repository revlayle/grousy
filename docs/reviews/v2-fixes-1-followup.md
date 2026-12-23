# Follow-up review: V2 fixes 1 (`v2-fixes-1`)

Branch `v2-fixes-1` at `5a97ad67`. Scope: the changes since `d196efb4`, the commit of the first review (`docs/reviews/v2-fixes-1.md`), and that review's three findings.

Verdict: ready

All three findings are fixed as the first review proposed, with tests, and nothing new was found in the changes.

## The first review's findings

1. **Must fix, memory at a constant pointer: fixed.** `VariableSymbol.IsVolatile` includes `IsConstantPlace`, and the special case for two constant pointers is gone. The failing program of the first review returns after its first interrupt (5,042 cycles with `--irq 5000`). Listings of 23 expressions with constant pointers (`u8` and `u16`, constant and variable index) now read memory left to right, once each except as noted below, as `main` does for a declared `volatile` array; the shapes that spec 11 rules out for `volatile` (bits moved, bitwise trees, the carry chain) fall back to the general code. The plain form is still `ldx i` / `lda $C000,x` with no pointer in zero page. Tests: five ways for a handler to write the byte, and a count of the reads and writes.
2. **Suggestion, words that overlap by one byte: fixed.** `MovedBits16` leaves them to the general code; the example gives `$32C2`. The test covers every count, for the three forms the general code gets right. What it gets wrong is under Known limitations, and is the same on `main`.
3. **Suggestion, the example's red strip: fixed.** With `TOP = 14`, VICE screenshots on PAL and NTSC show blue to the top edge, the split, and `READY.`; the cursor is on in the PAL one and off in the NTSC one.

## Findings

None.

## What was checked

- **Tests:** `dotnet test` on the branch: 13,327 compiler tests passed, 20 skipped, none failed. With `GROUSY_TARGET` set to `atari`, `apple2` and `nes`, without the C64 and validation tests: 12,505 passed on each, 3 skipped. `GROUSY_REAL=1` was not run; the status says it was not run again after the fixes either, since only `basic_split` differs in the compared builds.
- **Old compiler against new:** 400 random programs of 10 functions each, compiled and run by `main`'s compiler and the branch's, with memory compared. 381 compiled, with no difference; both compilers refused the other 19 (constants out of range). They mix constant pointers (8 and 16 bits) with variables, an array and a pointer variable over the same bytes, moved bits, terms with a low byte of 0, the carry chain, and overlapping words in the forms of finding 2.
- **Provisional choices (question 254):** (d) is gone; (a), (b) and (c) are not blocking, as before.

## Notes

- For a later milestone, not this branch's change: a `volatile` `u16` shifted by 8 or more reads only the byte it needs (`r = w >> 13` is `lda w+1` and five `lsr`; `w << 9` reads only the low byte), and spec 4 says that every byte is read once. `main` does the same for a declared `volatile` array. A constant pointer now does so too, where `main` read both bytes through the pointer. Either the code or the spec's sentence should change; it is a question for the spec session.

## Done when

- [x] Each item has its tests and matches its spec text.
- [x] The benchmark baseline and the skill's outputs are rewritten with the changes that move them (`BenchmarkTests` and `SkillTests` pass).
- [x] The validation programs give their known results. With `GROUSY_REAL=1`: by the coding session before the fixes, not repeated here.
- [x] The new example runs in VICE with BASIC's cursor blinking.
- [ ] After the merge: V2's C64 programs measured again, and the guide updated by the spec session.
