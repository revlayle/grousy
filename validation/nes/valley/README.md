# Valley

One of V1's hardware programs (roadmap V1, batch 7): a small NES program that uses scrolling, sprites,
the controller and bank switching. Written for this repository from the `grousy` skill; no license check
is needed. MIT-licensed, as the repository.

- **Scrolling:** a world 512 pixels wide, in the two nametables side by side (UxROM, vertical
  mirroring). The camera keeps the player 120 pixels from the screen's left edge, within the world;
  the NMI handler sets the scroll and the nametable bit from it.
- **Sprites:** the player is a ball of four 8x8 sprites; three birds fly right across the world, each
  placed on the screen from its place in the world and the camera, and hidden while off the screen.
- **The controller:** pad 1 moves the player (left, right, up, down); A switches the world.
- **Bank switching:** the tiles are in bank 0, copied to CHR RAM at the start. Each world is a module in
  a bank of its own, day in bank 1 and night in bank 2, with its palette and its tables (each column's
  ground and sky rows). Both implement `world_api` (`fill()` at `$8000`), so switching the world is
  selecting its bank and calling `world_api.fill()`, with rendering and the NMI off; `fill()` calls the
  fixed bank's `scenery.draw()`, which reads the bank's tables through pointers.

Until a button is pressed a demo moves the player: 60 frames still, 90 right, A (night), 30 right and
up, 60 right, then it stops; the birds go on.

## Files

- `src/main.grousy`: the main file: the board, the banks, the frame loop, the player, the birds, the demo.
- `src/world_api.grousy`: the worlds' interface.
- `src/day.grousy`, `src/night.grousy`: the worlds, each in its bank.
- `src/scenery.grousy`: fills the nametables from a world's tables (fixed bank).
- `src/art.grousy`: the tiles (bank 0). `src/tables.grousy`: the `const fn`s for the worlds' tables.
- `expected/demo-frame-400.txt`: the known result of the demo in the test suite's emulator.
- `expected/mesen.png`: the screenshot in Mesen at frame 400 (`GROUSY_REAL=1`).
- `gaps.md`: where the compiler, the language or the skill fell short.

## Building and running

```
grousy --target nes src/main.grousy            # build/nes/main.nes
Mesen build/nes/main.nes
```

## Known result

`ValidationTests.Hardware.cs`, with `NesChips` (NTSC timing, the scroll writes, PPU writes outside
vblank): `Valley_plays_its_demo_with_no_input` runs 400 frames with no input, and
`Valley_follows_the_pad` presses left from frame 30 (the player reaches the world's left edge), right
to the right edge, A, and up to the top. Each checks against C#: the player's place, the camera, the
world in the variable and in the selected bank, both nametables against the world's tables worked out
in C#, the palette, the tiles from bank 0, the sprite buffer against the player's and the birds'
places, no PPU write outside vblank, and the last scroll set in vblank from the camera. The demo's
nametables, palette and sprites are compared with `expected/demo-frame-400.txt`. With `GROUSY_REAL=1`,
Mesen's screenshot at frame 400 is compared with `expected/mesen.png`.

## Bytes

The fixed bank 995 bytes (code, tables and the NMI vector; 1,016 before V1 fixes 4), bank 0 (`art`) 216,
banks 1 and 2 (`day`, `night`) 194 each; 262 bytes of RAM (256 of them the sprite buffer). From the
`.lines` table: `frame` 33 bytes, `buttons` 48, `move` 156, `place_sprites` 146 (159 before V1 fixes 4),
`show_world` and `switch_world` 54, `scenery.draw` 127.
