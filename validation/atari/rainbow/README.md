# Rainbow

One of V1's hardware programs (roadmap V1, batch 7): a small Atari 8-bit effect that uses display-list
interrupts, player-missile graphics and POKEY. Written for this repository from the `grousy` skill; no
license check is needed. MIT-licensed, as the repository.

- **A display list of its own:** a title row, a band of 64 blank lines, and 15 text rows.
- **Display-list interrupts:** the title row's DLI colours the band's first 63 lines (a store to
  `WSYNC`, then to `COLBK`): a rainbow that scrolls a line a frame. Its last line is black: a colour
  written after `WSYNC` lands a few colour clocks into the next line, so the line after a change keeps
  the old colour at its corners, black on black at the band's end. It then points `VDSLST` at a
  second handler, whose DLI (at the end of the lower part's seventh row, line 167) gives the four
  players other colours below it; the vertical blank points `VDSLST` back at the first.
- **Player-missile graphics:** four players, single-line resolution, each a ball drawn with a blank
  row above and below (which erase the last frame's image: the balls move a line a frame at most),
  moving across on one sine wave and up and down on another.
- **POKEY:** channel 1 plays a 16-note melody, a note every 8 frames, and channel 2 a bass note every
  4 notes, both pure tones whose volume falls a step a frame (PAL dividers, worked out by a `const fn`).

The rainbow and the players move for 255 frames (about 5 seconds on PAL), then stay still while the
tune goes on, so that the emulator's screenshot is of a still picture.

## Files

- `src/main.grousy`: the program.
- `src/tables.grousy`: the `const fn`s: the sine waves, POKEY's dividers of the notes, the rainbow's colours.
- `expected/frame-200.txt`: the known result in the test suite's emulator.
- `expected/altirra-800-pal.png`: the screenshot in Altirra (`GROUSY_REAL=1`).
- `gaps.md`: where the compiler, the language or the skill fell short.

## Building and running

```
grousy --target atari src/main.grousy          # build/atari/main.xex
Altirra64 /hardware:800 /memsize:48K /pal build/atari/main.xex
```

## Known result

`ValidationTests.Hardware.cs`, `Rainbow_runs_its_display_list_interrupts_players_and_tune`: the program runs
in the test suite's emulator with `AtariChips` (`VCOUNT`, `WSYNC`, the vertical blank and the display list's
interrupts, read from the program's list) and the OS's NMI stub until the vertical blank counts frame 200.
Checked against C#: `VCOUNT` when the rainbow ends (line 103: the DLI at line 39 and 64 `WSYNC`s), the
players' lower colours, each player's position and its ball in player memory, and POKEY's dividers and
controls after 199 calls of `play()`. GTIA's and POKEY's registers, the players' memory and the screen
are compared with `expected/frame-200.txt`. With `GROUSY_REAL=1`, Altirra runs it on an 800 with 48 KB
(PAL) for 12 seconds and its screenshot is compared with `expected/altirra-800-pal.png`.

## Bytes and cycles

1,498 bytes from `$2000` (code, tables, the display list and the text; the display list is aligned to
256 bytes, 76 bytes of padding), and 2,692 bytes of variables (player memory, 2 KB, and the screen).
From the `.lines` table: `rainbow` 62 bytes, `lower` 24, `frame` 23, `move_players` 115, `play` 96.
The rainbow's loop is 25 cycles a line before the wait for `WSYNC`, so it keeps the CPU for the band's 64
lines, about 7,400 cycles a frame.
