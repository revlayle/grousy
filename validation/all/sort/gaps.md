# Gaps: sort

Found while writing the shell sort from the `tern` skill (V1 batch 6, 2026-12-02), for a spec session to sort.
Numbers from the C64 build.

1. **A 16-bit shift left by 7 is seven `asl`/`rol` pairs.** The generator's `x ^= x << 7` is 37 bytes and 73
   cycles. `x << 7` is `x >> 1` with the bytes moved up one (`lda x+1 / lsr / lda x / ror` gives the new high
   byte in A and the low byte's bit 7 in the carry), about 12 cycles. A code shape for constant shifts of 16-bit
   values by 7 (and by 9, which is a byte move and one shift: `x >> 9` is already short here). The generator runs
   256 times, so it costs about 15,000 of `sort.run()`'s 268,518 cycles; the maze's generator has the same line.

Nothing else: the sort's inner loop (`while j >= gap` with `break`, `values[j - gap]` on two tables) compiled to
what the skill's costs page says.
