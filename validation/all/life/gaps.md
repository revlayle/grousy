# Gaps: Life

Found while writing Life from the `grousy` skill (V1 batch 6, 2026-12-02), for a spec session to sort. Numbers from
the C64 build.

1. **A row's address from a byte (`grid + ((y & 15) as u16 << 5)`) is 45 bytes and 91 cycles,** with the call and
   return. The widened byte is shifted with five `asl`/`rol` pairs on a copy whose high byte starts at 0; `row()`
   is called 6,189 times, 563,199 cycles of the run's 8,969,220. A table of row addresses (`data ROWS: [u16; 16]`)
   would be faster, and is what an experienced 6502 programmer writes; the code shape is the sieve's gap 2. Kept as
   written, the way a user would first write it.
2. **"After a set number of frames"** (roadmap): the program runs a set number of generations (64) as fast as it
   can and stops, so the known result is the same on every machine whatever its speed, and needs no frame count in
   the test harness. Status, question 209 (not blocking).

The neighbour count (eight `adc (p),y` with the column in Y) compiled well: 45 bytes and 89 cycles for the line.

## V1 fixes 3

The gaps above were fixed in the compiler (decision 2026-12-02, roadmap "V1 fixes 3"); the program is unchanged.
C64 numbers, from `grousy run --profile` (the per-line table: bytes, cycles once, cycles in the run).

- **Gap 1, fixed** (spec 11, `t = (b as u16) << k`: each byte made from the byte on its own): `row()`'s line is
  31 bytes and 55 cycles instead of 45 and 91 (with the call and return); 340,395 cycles in the run instead of
  563,199. A table of row addresses would still be faster.

| | Code bytes | Cycles of the logic | Cycles to the end of `main` |
|---|---|---|---|
| Before | 381 | 6,879,731 | 8,969,220 |
| After | 367 | 6,676,168 | 8,726,333 |
