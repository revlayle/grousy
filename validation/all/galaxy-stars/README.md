# Galaxy Stars

A single-screen action game for the C64 by Rev. Layle, written in Prog8 and ported to Tern (V1's first
validation program; roadmap V1, decision 2026-11-21). MIT license (`LICENSE`).

- **Source:** the game's repository (`C:\game-dev\galaxy-star`), its Tern port in `tern/src/` on the branch
  `tern-port` at `fb0db78`, with V1 batch 2's changes: `hostiles.move`, `explode.restore_area` and
  `title.sweep_all` in plain Tern instead of assembly. The Prog8 original, the art tools and `compare.py` stay
  there.
- **Copied:** `src/` (the Tern source), `data/` (`chars.bin` and `sprites.bin`, which the game's art tool
  writes; `src/c64/video.tern` reads them from `../../data/` here, the game's repository from its `build/`) and
  `gaps.md` (the port's gap log).
- **Layout** (the split, roadmap V1 "Galaxy Stars on the Atari, the Apple II and the NES", first batch): the
  modules in `src/` are the game logic, shared by every machine (`main`, `game`, `demo`, `stars`, `explode`,
  `hostiles`, `player`, `quasar`, `score`, `tilemap`, and `assets`, the art's names); the C64 front end is in
  `src/c64/` (`video`, `input`, `sound`, `title`, `pages`), found through the platform folder (spec 2.2). The shared modules import
  no platform module and place nothing at a fixed address (`Galaxy_stars_shared_modules_name_no_machine`); what
  they need from a machine they name in the front end, listed below.
- **Atari** (`src/atari/`; roadmap V1, Galaxy Stars on the Atari): `tern --target atari src/main.tern
  -o galaxy-stars.xex`, 21,573 bytes, for an 800 with 48 KB or an XL/XE, PAL or NTSC (the game runs at PAL's 50
  ticks a second on both). BASIC must be off: the game uses the RAM under it (on an XL/XE, hold Option while
  booting; in Altirra, `/nobasic`). Controls: joystick 1, fire to boost (and to start a game from the title or a
  page), Esc pauses. The screen, HUD, messages, explosions, POKEY sound, the sprites (player-missile graphics reused down the
  screen), the title and the attract pages are built. Known result: `expected/atari-frame-2400.txt` (the demo, in
  the harness's emulator with `AtariChips`). With `TERN_REAL=1`, `Galaxy_stars_shows_its_scoring_page_in_altirra`
  compares an Altirra shot (800, 48 KB, PAL) of the SCORING page with `expected/altirra-800-pal-scoring.png`. The
  frame's time (`gaps.md`, step 4): a play tick takes about 12,500 cycles on average (17,190 at most) in the
  harness, `render()` the larger part; in Altirra no tick of the scripted game or the demo in the early galaxies ran past a VBI on PAL or
  NTSC; in galaxy 21 (55 stars, the heaviest) the demo ran late 13 times in 150 s on an 800 PAL and 76 on an 800XL
  NTSC (`gaps.md`, the colour test). Front-end choices are in
  `gaps.md`, "The Atari front end".
- **Build:** `tern --target c64 src/main.tern -o galaxy-stars.prg`: 18,605 bytes, `$0801-$50AD` (18,554 before
  the split, with the compiler of V1 fixes 4).
- **Known result:** `expected/frame-3000.txt`, the screen (`$C000`), colour RAM and VIC registers after 3,000
  frames with no input (title, attract pages, then the demo playing), checked by
  `ValidationTests.Galaxy_stars_plays_its_demo` in the test harness's emulator with `C64Chips` (the raster line
  and the VIC's raster interrupt at the line the game sets, from the cycle count) and a KERNAL IRQ entry stub at
  `$FFC0` (`ValidationTests.Kernal`). `tern run` has neither, so this result is the harness's, not `tern run`'s.
  With `TERN_REAL=1`, `Galaxy_stars_plays_its_demo_in_vice` runs it in VICE (`C:/Vice/bin/x64sc.exe`) for 60
  million cycles and compares the screenshot with `expected/vice-60M-cycles.png`: at most 1% of the pixels may
  differ, since VICE's timing varies by a frame or two from run to run (five runs: up to 0.29%).
  The deeper check is the game repository's `tools/compare.py --scenario game` against the Prog8 build: 7
  runs, 13,211 frames, every frame the same (4,706 cycles per play frame; Prog8 5,586).
  After the split (2026-12-03): every frame the same in all 7 runs, 4,727 cycles per play frame (4,718 before the
  split with the same compiler); `--scenario stars` (`src/check_stars.tern`): all results the same.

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

Messages arrive as C64 screen codes (`screen"..."` in `game.tern` and `demo.tern`), and a message's place is a
char row and column of a 40 x 25 screen, as in smashy smashy.
