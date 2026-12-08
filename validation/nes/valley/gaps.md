# Valley: gaps

Found while writing the program from the `grousy` skill (V1 batch 7). To be sorted by a spec session.
Bank switching with `implements`, the NMI handler and the world switch with rendering and the NMI off
worked at the first try.

1. **A 16-bit element updated from itself goes through a temporary.** `bird_x[i] = (bird_x[i] + 1) & 511`
   (`bird_x: [u16; 3]`) adds into a temporary pair and copies it to the element: `sta t / ... / sta t+1 /
   lda t / sta bird_x,x / lda t+1 / sta bird_x+3,x`. The low byte could be stored straight away, since the
   high byte needs only the carry: 8 bytes and 12 cycles a bird more than needed. A code shape.
2. **A linear struct array's index is worked out for each field.** In `place_sprites()`, `nes.oam[s].y = ...`
   then `nes.oam[s].x = ...` (`nes.oam` is `linear`, 4 bytes a sprite) each compute `s * 4` again
   (`lda s / asl a / asl a / tay`): 4 bytes and 7 cycles a field after the first. A code shape.
3. **A pointer cannot be read with the loop's register.** In `scenery.draw()`, `for column in 0..32
   using Y` with `ground[c]` (`ground: ptr u8`) is an error whose message says what to do ("Use 'using X'
   for that loop"). Not a gap: the message is clear.

## V1 fixes 4

Gaps 1 and 2 were code shapes (decision 2026-12-02), made in V1 fixes 4:

1. `bird_x[i] = (bird_x[i] + 1) & 511` stores each byte as soon as it is worked out, with no temporary
   pair: `lda bird_x,x / clc / adc #1 / sta bird_x,x / lda bird_x+3,x / adc #0 / and #1 / sta bird_x+3,x`
   (8 bytes and 12 cycles a bird less).
2. `nes.oam[s].y = ...` then `nes.oam[s].x = ...` work out `s * 4` once (`lda s / asl / asl / tay`) and
   keep it in Y for the next field; likewise the tiles and attributes in `main`.

`place_sprites` 159 -> 146 bytes, the fixed bank 1,016 -> 995. The demo's and the pad's results, which
check the birds and the sprite buffer, are unchanged.
