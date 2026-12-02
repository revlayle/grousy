# Gaps: Life

Found while writing Life from the `tern` skill (V1 batch 6, 2026-12-02), for a spec session to sort. Numbers from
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
