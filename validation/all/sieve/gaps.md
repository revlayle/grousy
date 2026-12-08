# Gaps: sieve

Found while writing the sieve from the `grousy` skill (V1 batch 6, 2026-12-02), for a spec session to sort into: the
compiler breaks the spec, a small language change, a code shape, or not a gap. Numbers from the C64 build.

1. **An element updated in place (`a[i] |= x`) with a computed index works out the index twice.** `mark()`'s
   `composite[(m >> 3) as u8] |= BIT[m.lo & 7]` is 68 bytes and 126 cycles: the 16-bit shift of `m` (a copy, then
   three `lsr`/`ror` pairs, 30 bytes) is done once to read `composite` and again to write it, though nothing
   between changes X. With the index in a local first (`var at: u8 = (m >> 3) as u8`, then `composite[at] |= ...`)
   the two lines are 36 bytes and 65 cycles, and `sieve.run()` takes 300,474 cycles instead of 437,663 (31% fewer).
   Likely the compiler breaking the spec rather than a code shape: spec 5 (Evaluation order) says "In a compound
   assignment the index is evaluated once … the same as `var i: u8 = pick()` then `counts[i] += 1` and with the
   same code" (decision 2026-11-22, question 185), and the two forms' code differs. The result is right only
   because this index has no side effect. The program keeps the first form, the one a user writes.
2. **A widened byte shifted left shifts both bytes from the start.** `collect()`'s
   `largest = ((i as u16) << 4) + ((b << 1) + 1) as u16` is 47 bytes and 85 cycles; the shift is four
   `asl`/`rol` pairs on a copy whose high byte is known to be 0. Small; the same shape as Life's gap 1.

Not gaps: `/` at run time (`i / 6` for the layout of the primes) is an error whose message says what to do; the
program counts rows and columns instead. The front end (`show`) is copied into each of the batch's five programs,
since a module cannot be imported from another folder (spec 2.2's planned quoted paths would allow it).

## V1 fixes 3

The gaps above were fixed in the compiler (decision 2026-12-02, roadmap "V1 fixes 3"); the program is unchanged.
C64 numbers, from `grousy run --profile` (the per-line table: bytes, cycles once, cycles in the run).

- **Gap 1, fixed** (spec 5: the index worked out once, the code of `var at: u8 = (m >> 3) as u8` then
  `composite[at] |= ...`): line 23 is 36 bytes and 65 cycles instead of 68 and 126; 146,403 cycles in the run
  instead of 283,248.
- **Gap 2, fixed** (spec 11, `t = (b as u16) << k`, and the byte added with the carry into the high byte):
  line 38 is 29 bytes and 49 cycles instead of 47 and 85; 25,335 cycles in the run instead of 47,855.

| | Code bytes | Cycles of the logic | Cycles to the end of `main` |
|---|---|---|---|
| Before | 278 | 437,663 | 497,692 |
| After | 225 | 278,527 | 338,556 |
