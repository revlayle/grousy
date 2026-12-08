# Bars: gaps

Found while writing the program from the `grousy` skill (V1 batch 7). To be sorted by a spec session.

1. **A data table's address cannot be shifted without `as u16`.** The sprite pointer is the sprite's
   address divided by 64. `(addr(ball) >> 6) as u8` gives "Only numbers can be shifted. Convert the
   value to a number with 'as'": `addr()` of a `data` table is a pointer, and the message's fix works
   (`(addr(ball) as u16 >> 6) as u8`, which the compiler folds to a constant). The skill says that
   `addr(f)` of a function is a `u16` constant, which is true; it does not show the sprite pointer.
   Likely not a gap; perhaps a line for the skill's sprite page.
2. **No code shape worth a fix.** The raster interrupt's listing has the shapes of spec 11. Small
   things: `lda bar` again after `inc bar` (the value is in memory only), and `lda top` after
   `sta top` with A changed in between by `bar = 0`, which the source orders.
3. **Not a gap: a grey dot.** A first version wrote the background colour (black) again in the
   frame's interrupt at line 250, in the lower border; VICE showed a one-pixel dot there, where the
   VIC-II showed the write. The write did nothing (the last bar sets black), so it went.

## V1 fixes 4

The developer saw the bars' left edges step by a line in VICE (decision 2026-12-02): bars 6 lines apart
landed on bad lines, where the VIC-II stops the CPU for about 40 cycles, and the colour change came a few
cycles into the next line, inside the display. A program change only: the bars are 8 lines apart, each
bar's interrupt on a line with `(line & 7) == 4` (so the top line moves in steps of a text row), the colour
is loaded before the wait for the next line and written after a fixed wait, in that line's right border,
and the sprites stay below the bars. Every line of the bars is one colour across the display in the VICE
shot (checked pixel by pixel; with the wait 5 steps shorter the change shows at x = 264). The raster
interrupt is 101 -> 116 bytes. A routine that starts a handler on the same cycle every time is its own
milestone ("C64 stable raster").
