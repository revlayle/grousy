# Bars

One of V1's hardware programs (roadmap V1, batch 7): a small C64 effect that uses the raster interrupt,
sprites and the SID. Written for this repository from the `grousy` skill; no license check is needed.
MIT-licensed, as the repository.

- **Raster interrupts:** the KERNAL is switched off (`c64.kernal_off`) and a chain of raster interrupts
  changes the background colour eight times a frame, eight lines apart, for eight bars of blue, cyan and
  white. Each interrupt sets the line of the next; the last one of a frame, at line 250 in the lower
  border, counts the frame and moves the bars' top line along a sine wave, in steps of a text row.
- **Straight edges:** each bar's interrupt comes on a line with `(line & 7) == 4`, so neither it nor the
  two lines after it is a bad line (where the VIC-II stops the CPU for about 40 cycles; the vertical scroll
  is 3). It loads the colour, waits for the next line to start, then waits a fixed 11 steps of 5 cycles,
  so its `$D021` write lands in that line's right border, where the background does not show, and the
  bar starts cleanly on the line after. The interrupt starts up to a few cycles late (it waits for the
  instruction it interrupts), which the border's 20 or so cycles absorb. The sprites stay below the bars,
  since the VIC reads sprite data at the ends of the lines a sprite is on, which would hold up the write.
- **Sprites:** eight sprites, the same ball (a filled circle worked out by a `const fn`), move on a sine
  wave, each 16 steps of 256 behind the one before, below the bars (y from 200 to 231); x goes from 48
  to 296, so some sprites are past 255 with bit 8 set in `$D010` (two at frame 200, five in the still
  picture).
- **The SID:** voice 1 plays a 16-note melody with a pulse wave, a note every 8 frames, and voice 2 a
  bass note with a triangle wave every 4 notes; each note's gate is released a frame before the next.

The bars and the sprites move for 255 frames (about 5 seconds), then stay still while the tune goes on,
so that the emulator's screenshot is of a still picture (VICE's autostart takes a varying time).

## Files

- `src/main.grousy`: the program.
- `src/tables.grousy`: the `const fn`s: the sine waves, the ball sprite, the SID's frequency values of the
  notes (PAL).
- `expected/frame-200.txt`: the known result in the test suite's emulator.
- `expected/vice.png`: the screenshot in VICE (`GROUSY_REAL=1`).
- `gaps.md`: where the compiler, the language or the skill fell short.

## Building and running

```
grousy --target c64 src/main.grousy            # build/c64/main.prg
x64sc -autostart build/c64/main.prg
```

## Known result

`ValidationTests.Hardware.cs`, `Bars_runs_its_raster_bars_sprites_and_tune`: the program runs in the test
suite's emulator with `C64Chips` (the raster line and its interrupt) until the interrupt at line 250
counts frame 200. Checked against C#: the line each bar's interrupt saw (`seen`, the frame's top line
plus 8 for each bar, never a bad line), the eight sprites' positions and `$D010` (not 0: some sprites are past 255), the
SID's frequency of voice 1 (the last note played) and voice 2 (the last bass note), and the melody's step. The VIC's and the SID's
registers, `seen` and the screen are compared with `expected/frame-200.txt`. With `GROUSY_REAL=1`, VICE
runs the program for 12 million cycles and its screenshot is compared with `expected/vice.png`.

## Bytes and cycles

1,421 bytes from `$0801` (code, tables, the sprite and the title; the sprite is aligned to 64 bytes,
61 bytes of padding). From the `.lines` table: the raster interrupt 116 bytes, `move_sprites` 93,
`play` 106. A bar's interrupt takes about 60 cycles, the wait for the next line (up to a line, 63
cycles) and the 56 cycles' wait into the border; the frame's interrupt about 60.
