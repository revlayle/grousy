# Gaps: maze

Found while writing the maze from the `grousy` skill (V1 batch 6, 2026-12-02), for a spec session to sort. Numbers
from the C64 build.

1. **`seed ^= seed << 7`** is 37 bytes and 73 cycles: the sort's gap 1 (the same generator).

Not gaps: the search with an explicit stack (`stack: [u8; 150]`, no recursion) and a column table made at compile
time (`[i % WIDTH for i in 0..CELLS]`, since `%` works only on constants) are what the skill says to write. The
choice among up to four neighbours takes the generator's low two bits less the count until below it, since there is
no `%` at run time; the C# model in the test does the same.

## V1 fixes 3

The gaps above were fixed in the compiler (decision 2026-12-02, roadmap "V1 fixes 3"); the program is unchanged.
C64 numbers, from `grousy run --profile` (the per-line table: bytes, cycles once, cycles in the run).

- **Gap 1, fixed** (the sort's gap 1): `seed ^= seed << 7` is 17 bytes and 26 cycles instead of 37 and 73;
  `maze.random` 12,218 cycles instead of 19,221.

| | Code bytes | Cycles of the logic | Cycles to the end of `main` |
|---|---|---|---|
| Before | 400 | 127,423 | 201,839 |
| After | 380 | 120,420 | 194,842 |
