# Smashy Smashy

A platformer for the Commodore 64, the Atari 8-bit, the Apple II and the NES, written in Grousy: one game logic,
shared, and a front end for each machine that shows what that machine does well. Each level is one screen, except on
the NES, whose screen is narrower and scrolls across the level with the player. Run and jump across the platforms,
smash bricks and enemies, and grab the level's 10 treasures before the clock runs out. The Apple II version gives its
known results in the test suite's emulator and in AppleWin (an enhanced IIe); its controls and sound have not been
tried by hand. The NES version was played in Mesen to level 3, with no problems found. That was the build of
`d3b7375`, before PAUSED and the game over's lines were centred on the screen. Nobody has played it since that
change, or on a real NES.

## Build

Only the compiler is needed: the art is in `data/` in the form the build reads. From this folder:

```
grousy grousy.json                  # all four builds (build/c64/smashy.prg, ...)
grousy grousy.json c64              # build/c64/smashy.prg, 21,006 bytes
grousy grousy.json atari            # build/atari/smashy.xex, 22,095 bytes
grousy grousy.json apple2           # build/apple2/smashy.system, 22,263 bytes, and build/apple2/attract.bin
```

In the Grousy repository, without an installed `grousy`, use `dotnet run --project ../../src/Grousy.Cli --` in its place.
Each build writes its files into its own folder, `build/<build>/`: the program, the listing (`.lst`), the line table (`.lines`) and the labels (`.vs` for
VICE, `.lbl` for Altirra, `.sym` for AppleWin). The Apple II has its own main file, and its build in `grousy.json` has the memory map
that keeps the program off the hi-res pages and has an overlay area in page 2: the same build writes the overlay,
`attract.bin` (2,038 bytes: the title and the pages). The NES has its own main file too, for its board (MMC1, with 8 KB of RAM):

```
grousy grousy.json nes              # build/nes/smashy.nes, 32,784 bytes: 32 KB and the header
```

## Run

- **C64:** in VICE, `x64sc -autostart build/c64/smashy.prg`. A joystick in port 2.
- **Atari:** in Altirra, `Altirra64 build/atari/smashy.xex`, on an 800 with 48 KB or an XL/XE, PAL or NTSC (NTSC runs
  the game at PAL's 50 ticks a second). A joystick in port 1. BASIC must be off: the game uses the RAM under
  it (on an XL/XE, hold Option while booting; in Altirra, `/nobasic`).
- **NES:** in Mesen, `Mesen build/nes/smashy.nes`, at 60 or 50 Hz. Controller 1.
- **Apple II:** put the `.system` file and the overlay on a ProDOS disk (in the Grousy repository, in
  PowerShell, ``pwsh .claude/skills/grousy-emulators/scripts/apple2-disk.ps1 build/apple2/smashy.system smashy.po build/apple2/attract.bin@`$4000``) and boot it, on
  a IIe or a II+ with a language card. Leave the disk in the drive: the title is loaded again after each game.
  - **Controls:** a joystick (a II+ needs one), or on a IIe the arrow keys, with Open Apple or Solid Apple as fire.
    Those are joystick buttons 0 and 1; in AppleWin they are Left Alt and Right Alt. With an arrow kept down, a
    second Esc is not seen, so the game stays paused until the arrow is let go or another key is pressed. AppleWin
    keeps Alt+Esc from Windows, so pausing during a jump should not switch windows there. With its
    `-no-hook-system-key` switch, Windows gets Alt+Esc instead.
  - **Speed,** in ticks a second (50 is the C64's speed), from play in the test suite's emulator, 20 runs of 6,000
    frames for each row:

    | Machine | Ticks a second |
    |---|---|
    | IIe with the keys, 60 Hz / 50 Hz | 49.9 to 50.1 / 50.0 to 50.1 |
    | IIe with a joystick, 60 Hz / 50 Hz | 49.2 to 50.1 / 49.1 to 50.1 |
    | II+ with a joystick, 60 Hz | 49.0 to 51.3 (an earlier build: up to 52.8, about 6% fast) |

    The IIgs and the IIc are not tested. From the code, a 50 Hz IIgs runs at 41.7: the game always leaves out every
    sixth frame on a IIgs, since its faster CPU could be taken for a 50 Hz machine.

## Controls

| | |
|---|---|
| Left / right | run |
| Fire (Open Apple or Solid Apple on a IIe's keyboard; A or B on the NES) | jump; hold it for a higher jump |
| Down in the air | smash down |
| Fire on the title (or Start on the NES) | start a game |
| Run/Stop (C64), Esc (Atari, Apple II), Start (NES) | pause and resume |

Smash a brick twice to break it. Land on an enemy to bonk it, smash it to destroy it. Enemies steal treasures:
bonk them to get them back. The pages after the title (HOW TO PLAY, SCORING) say the same, with the scores.

## Layout

The game logic is in `src/` and names no machine's addresses: `game` (the game's states: title, READY?, play,
pause, level complete, game over), `actors`, `player`, `enemies`, `nav` (the enemies' route tables, rebuilt in
slices in the time each frame leaves), `levelgen`, `score`, `tilemap`, and `assets` (the art's names). Each front
end is a platform folder (spec 2.2) with the same modules, `video`, `sound`, `input`, `title`, `pages` and
`popup`: a shared module that imports `video` gets the target's.

- **`src/c64/`:** multicolour characters, hardware sprites, the shake through the VIC's scroll register, a raster
  split for the SCORING page's colours, SID sound. The map rebuild's budget is counted in raster lines from the
  frame IRQ.
- **`src/atari/`:** its own display list: a HUD row of ROM-font text (ANTIC mode 2), then the playfield in ANTIC
  mode 4, whose characters are the C64's multicolour ones, so `video` loads `data/chars.bin` with only the
  treasures recoloured (at compile time). Each row's own colour comes from a display-list interrupt (red bricks,
  the blue floor); PF3, the inverse characters' colour, is for the gold treasures and the fast-fall target. The
  C64 tells the five treasures of a tier apart only by colour, so here they are dark grey, silver, dark grey over
  red, red and gold, from the playfield's colours (the red is PF2, the bricks'). Messages and page text use a
  hand-made 3 x 7 font; the shake is VSCROL; sound is POKEY channel 1 with the C64's effect tables. The sprites
  (`sprites`): player-missile graphics reused down the screen by the DLIs, 5 slots (4 players and the missiles as
  a fifth) for the player, 5 enemies and 2 popups, one colour each, converted from `data/sprites.bin` at compile
  time; an object that does not fit in a band is left out, a different one each frame. The title's falling block
  letters have colour bands set per row by a DLI of their own. The game's own immediate VBI counts owed ticks (a
  long frame borrows from the next); the map rebuild's budget is counted from VCOUNT.

- **`src/apple2/`**: hi-res graphics, the
  C64's screen at 7/8 of its size each way, so a character cell is one byte by 7 lines and a tile 2 bytes by 14.
  The tiles are converted from `data/chars.bin` at compile time, each treasure's colour one of the hi-res
  colours. The sprites (`sprites`) are drawn in software on the page not on show, each frame stored once
  and shifted and masked through tables; erasing one draws the map's tiles again. No scrolling, so the actors
  jitter and the speaker thumps in place of the shake. The logic runs 50 ticks a second, counted from the vertical
  blank on a IIe (which times a frame at the start to tell 50 Hz from 60) and estimated from the work done on a II+; the drawing, about every second tick (on a II+ with
  a joystick about two in five), gives way when a tick is due. Speaker sound. The title is lo-res with four lines of text; it and the pages (`attract`) are an
  overlay in hi-res page 2's memory, which the game draws over, so `title` loads it again after each game.

- **`src/nes/`:** the 320-pixel playfield at its full size in two nametables, with the camera following the player, and
  the HUD above a sprite 0 split, so that it does not scroll. Each cell of the map is 2 x 2 tiles with its own palette.
  The game changes a copy in RAM, and the NMI handler sends the cells that changed, a few in each vblank. The player,
  the enemies and the popups are 8 x 16 sprites in the C64's colours. Their order changes on each tick, so on a
  crowded line they flicker and none stays hidden. The title's letters fall as sprites and land as tiles, and its
  colour bands only change the palette. PAUSED and the game over's lines are centred on the
  screen, to within 4 pixels, and the other messages are centred on the playfield. The shake is the scroll
  registers, and the sound is the APU with the C64's
  effect tables. 50 ticks a second: at 60 Hz every sixth frame has none. The map rebuild does 3 slices a tick.

`gaps.md` is the port's gap log: what writing the game in Grousy found, and the cycle measurements behind the Atari
front end's choices.

## Known results

The test suite (`ValidationTests*.cs` in `tests/Grousy.Compiler.Tests/Programs/`) builds each version and plays each in
its emulator, with the chips the game needs added to the CPU (`C64Chips`: the raster line and its interrupt, the
joystick; `AtariChips`: VCOUNT, WSYNC, the VBI and the DLIs from the display list, the joystick). `grousy run` has
none of these, so these results are the test harness's.

- `expected/frame-2500.txt` (C64) and `expected/atari-frame-2500.txt` (Atari): the score, time, level, treasures,
  kills, high score, the screen and the sprites after 2,500 frames of a scripted joystick (through the title into
  a game, running, jumping and smashing; the first game ends and the second is being played).
- `expected/apple2-tick-2000.txt` (Apple II): the game logic's state after 2,000 ticks of play, over more than one
  game, each with a set seed, the script going on by ticks, on a IIe with the keys (at 60 and 50 Hz) and a II+ with the joystick. It does not depend on how fast the code runs.
- `expected/nes-tick-2000.txt` (NES): the same for the NES, at 60 Hz, at 50 Hz and on a 50 Hz clone. It is the same state
  as the Apple II's.
- `expected/levels.txt` (all four machines): 20 levels generated from set seeds, with their
  platforms and links, and a hash of their route tables. Every machine is compared with this one file.
- More NES tests (`NesChips`: the vblank and its NMI at 60 or 50 Hz, sprite 0's hit, and when the PPU is written) check
  that the PPU is written only in vblank and the split comes under the HUD, the map's tiles and palettes and the
  sprites in play, the places of PAUSED and the game over's lines, the tiles after a pause, a crowded line, a level's
  end, the title and the pages, the ticks at each rate, the pad, and each
  game's random seed. The decimal arithmetic is compared with C# on all four machines.
- More Apple II tests (`Apple2Chips`: the vertical blank at 60 or 50 Hz, the keyboard, the
  buttons and a joystick) start a game on a IIe and a II+ and check the ticks, the timer and the player's move; check
  a II+'s speed with the joystick on three levels, and each game's random seed on both machines; play a scripted
  game on a IIe at 60 and 50 Hz (level 1 with the keys, level 5 with the joystick) and check the background of both pages, the
  player's pixels, the ticks and the time between polls; check which machines are taken for a 50 Hz IIe, and the ticks at both rates
  (also on a simulated IIgs); check the joystick's limits, the Apple keys with each arrow and Esc, how high a jump
  goes when its key is let go early, that the space bar does nothing, and that each burst of noise differs; complete a level; load the title again after a game, or wait for the disk;
  and time the title and the pages on both machines.
- With `GROUSY_REAL=1`: the SCORING page in VICE (25 million cycles, `expected/vice-25M-cycles.png`) and in Altirra
  (an 800, PAL, `expected/altirra-800-pal-scoring.png`) and in
  AppleWin (an enhanced IIe, `expected/applewin-iie-scoring.png`), and in
  Mesen (frame 1,500, `expected/mesen-scoring.png`), each screenshot within 1% of the pixels of the expected
  one.

## History and license

Smashy Smashy was designed by Rev. Layle and written with Claude in Prog8, to show how a language model works
with Prog8 given the right harness and tools. It was then ported to Grousy the same way, from the `grousy` skill: first
the C64 version (checked against the Prog8 build: 200 generated levels, 60,000 play frames and 3 whole runs of
15,000 frames, the same throughout), then split into shared logic and a C64 front end, then the Atari, Apple II and NES front ends.
The Prog8 original and the art tools stay in the game's own repository.

MIT license (`LICENSE`). The art is placeholder.
