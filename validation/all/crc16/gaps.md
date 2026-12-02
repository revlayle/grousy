# Gaps: CRC-16

Found while writing the CRC from the `tern` skill (V1 batch 6, 2026-12-02), for a spec session to sort. Numbers
from the C64 build.

1. **A 16-bit value tested against a constant mask works on both bytes.** `bits()`'s `if crc & $8000 != 0` is 20
   bytes and 26 cycles: `and #$00` on the low byte, both bytes stored to a temporary, and both tested. Only the
   high byte's bit 7 matters (`lda crc+1 / bmi`, or `bpl` to the `else`: 4 bytes, 5 cycles). Written as
   `if crc.hi & $80 != 0`, `crc.bits` takes 84,997 cycles for its 265 bytes instead of 125,277 (32% fewer). A code
   shape: an `&` with a constant whose low (or high) byte is 0 needs only the other byte, and a test against 0
   needs no temporary. The program keeps the first form, the one a user writes (and the usual way to write a CRC).

Not gaps: the table is made by a `const fn` (a `for` over 8 bits) and a list comprehension, as `language.md`
says, and costs nothing at run time. The bytes "123456789" are a list of numbers, since a string literal is in each
machine's encoding (the Apple II's has the high bit set): written that way on purpose, as the spec says.
