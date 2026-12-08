# Gaps: sort

Found while writing the shell sort from the `grousy` skill (V1 batch 6, 2026-12-02), for a spec session to sort.
Numbers from the C64 build.

1. **A 16-bit shift left by 7 is seven `asl`/`rol` pairs.** The generator's `x ^= x << 7` is 37 bytes and 73
   cycles. `x << 7` is `x >> 1` with the bytes moved up one (`lda x+1 / lsr / lda x / ror` gives the new high
   byte in A and the low byte's bit 7 in the carry), about 12 cycles. A code shape for constant shifts of 16-bit
   values by 7 (and by 9, which is a byte move and one shift: `x >> 9` is already short here). The generator runs
   256 times, so it costs about 15,000 of `sort.run()`'s 268,518 cycles; the maze's generator has the same line.

Nothing else: the sort's inner loop (`while j >= gap` with `break`, `values[j - gap]` on two tables) compiled to
what the skill's costs page says.

## V1 fixes 3

The gaps above were fixed in the compiler (decision 2026-12-02, roadmap "V1 fixes 3"); the program is unchanged.
C64 numbers, from `grousy run --profile` (the per-line table: bytes, cycles once, cycles in the run).

- **Gap 1, fixed** (spec 11, `w = v << 7`, as an operand of `^` with no temporary): `x ^= x << 7` is 17 bytes
  and 26 cycles instead of 37 and 73 (`lda x+1 / lsr / lda x / ror / eor x+1 / sta x+1 / lda #0 / ror / eor x /
  sta x`); `sort.fill` 27,153 cycles instead of 39,185.

| | Code bytes | Cycles of the logic | Cycles to the end of `main` |
|---|---|---|---|
| Before | 278 | 268,518 | 316,638 |
| After | 258 | 256,486 | 304,606 |
