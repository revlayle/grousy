# Galaxy Stars

A single-screen action game for the C64 by Rev. Layle, written in Prog8 and ported to Grousy (V1's first
validation program; roadmap V1, decision 2026-11-21). MIT license (`LICENSE`).

- **Source:** the game's repository (`C:\game-dev\galaxy-star`), its Grousy port in `grousy/src/` on the branch
  `grousy-port` at `fb0db78`, with V1 batch 2's changes: `hostiles.move`, `explode.restore_area` and
  `title.sweep_all` in plain Grousy instead of assembly. The Prog8 original, the art tools and `compare.py` stay
  there.
- **Copied:** `src/` (the Grousy source), `data/` (`chars.bin` and `sprites.bin`, which the game's art tool
  writes; `src/c64/video.grousy` reads them from `../../data/` here, the game's repository from its `build/`) and
  `gaps.md` (the port's gap log).
- **Layout** (the split, roadmap V1 "Galaxy Stars on the Atari, the Apple II and the NES", first batch): the
  modules in `src/` are the game logic, shared by every machine (`main`, `game`, `demo`, `stars`, `explode`,
  `hostiles`, `player`, `quasar`, `score`, `tilemap`, and `assets`, the art's names); the C64 front end is in
  `src/c64/` (`video`, `input`, `sound`, `title`, `pages`), found through the platform folder (spec 2.2). The shared modules import
  no platform module and place nothing at a fixed address (`Galaxy_stars_shared_modules_name_no_machine`); what
  they need from a machine they name in the front end, listed below.
- **Atari** (`src/atari/`; roadmap V1, Galaxy Stars on the Atari, Galaxy Stars' Atari colour, and its multicolour HUD
  and fixes): `grousy --target atari src/main.grousy -o galaxy-stars.xex`, 22,481 bytes, for an 800 with 48 KB or an XL/XE, PAL or NTSC (the game runs
  at PAL's 50 ticks a second on both). BASIC must be off: the game uses the RAM under it (on an XL/XE, hold Option
  while booting; in Altirra, `/nobasic`). Controls: joystick 1, fire to boost (and to start a game from the title or a
  page), Esc pauses. The screen, HUD, messages, explosions, POKEY sound, the sprites (player-missile graphics reused
  down the screen), the title and the attract pages are built. Colour: ANTIC mode 4 with a palette per character row
  (a DLI loads each row's PF2 and PF3, the two colours its stars want most), the stars' art spread over PF0-PF3,
  colour cycling of the stars in the VBI, a colour per scan line on the title's logo, and every colour from a PAL or
  an NTSC table chosen at start-up. All text, the HUD's too, is in one hand-made 3 x 7 font in mode 4; the HUD's
  and SCORING's icons are two characters wide (`gaps.md`, "Galaxy Stars' Atari multicolour HUD and fixes"). Known result: `expected/atari-frame-2400.txt` (the demo, in the harness's emulator
  with `AtariChips`). With `GROUSY_REAL=1`, `Galaxy_stars_shows_its_scoring_page_in_altirra` and `..._on_ntsc` compare
  Altirra shots of the SCORING page (800, 48 KB, PAL; 800XL, 64 KB, NTSC) with `expected/altirra-800-pal-scoring.png`
  and `altirra-800xl-ntsc-scoring.png`. The frame's time (`gaps.md`, "Galaxy Stars' Atari colour: the front end"): in
  galaxy 21 (55 stars, the heaviest) the demo kept about as many ticks as before the colour on an 800 PAL (7,365 of
  150 s, late 12 to 143 times depending on the path the demo takes; 13 before), but on an 800XL NTSC it loses about
  2.5% of its ticks and was late 122 times (76 before). Front-end choices are in `gaps.md`, "The Atari front end".
- **Apple II** (`src/apple2/`; roadmap V1, Galaxy Stars on the Apple II): `grousy --target apple2 src/apple2/main.grousy
  -o galaxy.system`, its own main file (the memory block around both hi-res pages), 25,607 bytes, a ProDOS 8 system
  file for an Apple II with 64 KB: an enhanced IIe, or a II+ with a language card (`.claude/skills/grousy-emulators/scripts/apple2-disk.ps1` puts
  it on a ProDOS boot disk). Controls: a joystick, or the arrow keys on a IIe or IIgs; fire is button 0 or 1, which
  are also the Open Apple and Solid Apple keys (Left and Right Alt in AppleWin), to boost or start; Esc pauses.
  Hi-res on both pages, drawn on the page not on show; the stars in hi-res's five colours; the 8 objects as software
  sprites (the player white, the hostiles orange), with the game's messages drawn in front of them; the speaker
  for sound; 50 ticks a second on a IIe or IIgs (the vertical blank), estimated on a II+. Known
  result: `expected/apple2-frame-3600.txt` (the title, both pages and the demo on a IIe at 60 Hz, in the harness's
  emulator with `Apple2Chips`). With `GROUSY_REAL=1`, `Galaxy_stars_shows_its_scoring_page_in_applewin` compares an
  AppleWin shot of SCORING with `expected/applewin-iie-scoring.png`. Front-end choices and the frame's time are in
  `gaps.md`, "The Apple II front end".
- **NES** (`src/nes/`; roadmap V1, Galaxy Stars on the NES): `grousy --target nes src/nes/main.grousy -o galaxy-stars.nes`,
  its own main file (the board), 32 KB for MMC1 (mapper 1, CHR RAM, 8 KB of RAM), NTSC or PAL (50 ticks a second
  on both). Controls: the pad, A or B to boost (and to start a game), Start pauses. The 320-pixel playfield at full
  size in two nametables, scrolled with the player under a HUD kept still by a sprite 0 split; markers at the
  screen's edges for hostiles, the quasar and stars out of view; the game's messages centred on the screen with the
  camera still; the APU for sound; the shared `score.grousy`, whose `bcd` calls use the library's NES version (no decimal mode). Known result:
  `expected/nes-frame-2700.txt` (the demo, in the harness's emulator with `NesChips`). With `GROUSY_REAL=1`,
  `Galaxy_stars_shows_its_scoring_page_in_mesen` compares Mesen's frame 1,700 (SCORING) with
  `expected/mesen-scoring.png`. Front-end choices are in `gaps.md`, "The NES front end".
- **Build:** `grousy --target c64 src/main.grousy -o galaxy-stars.prg`: 18,643 bytes, `$0801-$50D3` (18,697 before
  `bcd.add` returned the wrap; 18,605 before the score moved to the `bcd` library; 18,554 before the split, with the
  compiler of V1 fixes 4).
- **Known result:** `expected/frame-3000.txt`, the screen (`$C000`), colour RAM and VIC registers after 3,000
  frames with no input (title, attract pages, then the demo playing), checked by
  `ValidationTests.Galaxy_stars_plays_its_demo` in the test harness's emulator with `C64Chips` (the raster line
  and the VIC's raster interrupt at the line the game sets, from the cycle count) and a KERNAL IRQ entry stub at
  `$FFC0` (`ValidationTests.Kernal`). `grousy run` has neither, so this result is the harness's, not `grousy run`'s.
  With `GROUSY_REAL=1`, `Galaxy_stars_plays_its_demo_in_vice` runs it in VICE (`C:/Vice/bin/x64sc.exe`) for 60
  million cycles and compares the screenshot with `expected/vice-60M-cycles.png`: at most 1% of the pixels may
  differ, since VICE's timing varies by a frame or two from run to run (five runs: up to 0.29%).
  The deeper check is the game repository's `tools/compare.py --scenario game` against the Prog8 build: 7
  runs, 13,211 frames, every frame the same (4,706 cycles per play frame; Prog8 5,586).
  After the split (2026-12-03): every frame the same in all 7 runs, 4,727 cycles per play frame (4,718 before the
  split with the same compiler); `--scenario stars` (`src/check_stars.grousy`): all results the same.
  With the score on the `bcd` library (2026-12-12, `gaps.md` "Galaxy Stars' score on `bcd`"): every frame the same in
  all 7 runs, 4,697 cycles per play frame (4,727 before with the same compiler; code placement, not the score).
  With `bcd.add`'s wrap instead of `bcd.less` (2026-12-12, `gaps.md` "`bcd` returns the wrap"): every frame the same in
  all 7 runs, 4,691 cycles per play frame; a score event (`score.add_once`) 213 -> 125 cycles.

## The front end's interface

What the shared modules call or read, so what each platform folder provides with the same names:

- **`video`:** `init`, `start_frame_irq`, `wait_frame`, `clear_screen`, `game_mode`, `draw_hud`, `hud_text`,
  `hud_clear`, `hud_score`, `hud_time`, `hud_mult`, `hud_lives`, `hud_invincible`, `test_readout`; the playfield:
  `draw_playfield`, `draw_tile`, `restore_tiles`, `message`, `message_hundreds`, `MSG_COLOR`, `TILES_AT` and
  `COVER_AT` (where `tilemap.tiles` and `explode.cover` go: `$C400` and `$C600` on the C64, where `compare.py`
  reads them), `specks` and `SPECK_KINDS`; the stars' looks (`stars.shown_char` and `stars.shown` hold them):
  `star_char`, `star_color`, `STAR_KINDS`, `star_hit1`, `star_hit2`, `SWELL_BIG`, `SWELL_SMALL` and their
  `_COLOR`s, `WARNING_COLOR`, and `color_tile`, `look_tile`; the explosions: `explosion_start` (draws the flash,
  counts `explode.cover`, lists the stars in `explode.caught_stars` and returns how many) and `explosion_step`
  (the frame of `explode.stage`, only on the tiles the explosion is the newest on); the sprites: `set_sprite`,
  `hide_sprite`, `hide_sprites`, `draw_hostiles`, `PLAYER_COLOR`, `player_glow`, `player_die`,
  `player_invincible`, `QUASAR_COLOR`.
- **`input`:** `read`, `held`, `pressed`, `UP`/`DOWN`/`LEFT`/`RIGHT`/`FIRE`/`STOP`, `pilot`, `start_pilot`,
  `stop_pilot`, `seed_random` (sets `stars.rnd_*`).
- **`sound`:** `init`, `play` and the effect names.
- **`title`:** `run`, `game_over` (after `score.update_high`); **`pages`:** `how_to_play`, `scoring`.

Messages arrive as C64 screen codes (`screen"..."` in `game.grousy` and `demo.grousy`), and a message's place is a
char row and column of a 40 x 25 screen, as in smashy smashy.
