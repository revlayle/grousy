# Picture: gaps

Found while writing the program from the `grousy` skill (V1 batch 7). To be sorted by a spec session.

1. **A 16-bit rotate and a byte added in one statement.** The checksum's loop is
   `sum = (sum << 1) + (sum >> 15) + p[i]`, with `sum: u16` and `p: ptr u8`. The compiler widens
   `p[i]` into a temporary pair first (`lda (p),y / sta t / lda #0 / sta t+1`), works out `sum >> 15`
   with seven `lsr`s into another pair, and adds both with two 16-bit adds: 80 bytes, about 93 cycles
   a byte. Measured with `grousy bench --target apple2 --fn checksum` over the 8 KB page:

   | Form | Bytes | Cycles |
   |---|---|---|
   | as written, one statement | 80 | 762,236 |
   | `sum = (sum << 1) + (sum >> 15)`, then `sum += p[i]` | 69 | 639,410 |
   | the rotate in `asm` (`lda sum+1 / asl a / rol sum / rol sum+1`), then `sum += p[i]` | 46 | 311,859 |

   Two code shapes: a byte added to a 16-bit sum within a longer expression could be `adc` with the
   carry into the high byte, as `sum += p[i]` alone is; and `w >> 15` is the top bit (`lda w+1 / asl a /
   lda #0 / rol a`, as V1 fixes 3 did for 8-bit `>> 7`), which makes `(w << 1) + (w >> 15)` a rotate.
   The program keeps the form a user writes.
2. **The test harness: files that are written.** `grousy run`'s MLI stand-in reads only the build's
   overlay files, and stops the run at a call that writes (`io.save`). The test project now has
   `ProDosFiles`, a trap at the MLI with files in memory (CREATE, OPEN, READ, WRITE, CLOSE, SET_EOF,
   GET_EOF, GET_FILE_INFO, SET_FILE_INFO). Not a compiler gap; `grousy run` stays as it is (roadmap).
3. **Not a gap: the rose is dotted.** 256 points of a curve about 1,500 pixels long; more points would
   need a longer table, and the picture is only something to save.

## V1 fixes 4

Gap 1 was sorted into two code shapes (decision 2026-12-02), both made in V1 fixes 4. `w >> 15` brings
the top bit round through the carry (`lda sum+1 / asl a / lda #0 / rol a`), and a term whose high byte is
known to be 0 (`p[i]`, `sum >> 15`) goes into the 16-bit add from where it is, with the carry into the
high byte. There is no rotate shape: `(sum << 1) + (sum >> 15)` stays a shift and an add. The line as
written, measured as above with `grousy bench --target apple2 --fn checksum`:

| Form | Bytes | Cycles |
|---|---|---|
| as written, before V1 fixes 4 | 80 | 762,236 |
| as written, after | 52 | 370,126 |
| the rotate in `asm`, then `sum += p[i]` (above) | 46 | 311,859 |

The checksum the test checks is unchanged, and computed with the new shapes.
