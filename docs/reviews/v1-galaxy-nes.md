# Review: V1, Galaxy Stars on the NES (`v1-galaxy-nes`)

Reviewed 2026-12-07, branch at `31fbb85` (from `main` at `976f293`), six commits. Roadmap "V1: Galaxy Stars on the
NES"; decision 2026-12-06, "Galaxy Stars' NES playfield". First review of this branch.

## Verdict

Verdict: ready

- The front end does what the decision asks: the 320-pixel playfield in two nametables under a sprite 0 split, the
  camera on the player and clamped 8 pixels past each wall, markers at both edges for hostiles, the quasar and star
  rows out of view (after the objects in the buffer), the centre messages centred on the screen with the camera held
  still, the HUD in 32 columns on nametable row 2, 50 ticks a second at 60 Hz and 50 Hz.
- `dotnet test` in `../6502-language-dev` on `31fbb85`: 12,295 compiler tests passed, 16 skipped (`TERN_COMPARE` and
  the `TERN_REAL` checks), 0 failed. With `TERN_REAL=1` from PowerShell, `Galaxy_stars_shows_its_scoring_page_in_mesen`
  passed.
- A CLI build of `src/nes/main.tern` gives the sizes `docs/status.md` and `gaps.md` give: fixed bank 14,722 bytes,
  bank 0 13,111 of 16,368, variables 1,534 bytes in the NES's RAM and 3,286 in the board's, no warnings (the shared
  `score.tern`'s `sed` warning is gone with the NES copy).
- No compiler, library, shared-module or other front-end change: `git diff main...v1-galaxy-nes` on `src`, `examples`,
  `validation/c64`, `validation/all/galaxy-stars/src/*.tern` and the `c64`, `atari` and `apple2` folders is empty, so
  those builds and smashy smashy are unchanged.
- No must-fix items; one suggestion. One done-when item is the developer's alone and still open: the look in Mesen at
  the markers, the messages and the HUD (and the provisional colours). Merge after that, not before.

## Findings

### 1. Suggestion: the NES `score.tern`'s `raise_next` and `add_acc` have no test of their own

`validation/all/galaxy-stars/src/nes/score.tern:178` (`raise_next`) and `:205` (`add_acc`). The three BCD adds are new
code on this branch (gap 36), and only `add_once` is checked against C#
(`Galaxy_stars_adds_scores_in_bcd_on_the_nes`, six cases, the 999999 clamp included). `raise_next` returns the carry
out of `next_hi`, which sets `no_more_lives`; no test reaches it (the overflow needs a score of 99,700,000 points),
and `add_acc` is reached only through `init()`'s table and the time bonus, which the known result does not show
directly. They share `digit_add`, so the risk is small, but a mistake in `raise_next`'s return (the one line that is
not a `digit_add`) would show only at that score: `next` would wrap to a small value and the extra lives would start
again. Add cases in the style of the `add_once` theory, compared with C#: `raise_next` from `next` = `$000000`
(`$003000`, returns 0), `$099700` (`$102700`, returns 0) and `$997000` (wraps to `$000000`, returns 1); `add_acc` with
`bonus` = `$9999` plus `$0001` (wraps to `$0000`) and `$0123` plus `$0877` (`$1000`).

## What was checked

- **The playfield and the camera** (`sprites.move_camera`, `sprites.begin`): `camera` is the scroll plus `MARGIN`,
  0 to 80; `scroll_x = camera - 8` with nametable `$2400` when `camera < 8` shows the second nametable's empty column
  31 at the left, and at `camera = 80` the right 8 pixels are its empty column 8. The cells' addresses (`cell_address`,
  `attr_lo`, `attr_of`) and `set_palette`'s quarter for a cell row `r` (nametable row `4 + 2r`: the attribute byte's
  top half when `r` is even) are right; `WrongGalaxyNesBackground` checks every cell's tiles and palette bits against
  the map in the PPU.
- **The cell queue:** 240 cells and a 256-entry queue, with `waiting` keeping each cell in it once, so it cannot
  overrun. `changed` stores the cell before moving `head`; a cell sent while being changed is queued again. A shared
  attribute byte is always sent whole from `attr`, so a neighbour's quarter is never stale.
- **The NMI:** OAM and the scroll are taken only when `render()` is not building them; the HUD costs 3 cells and the
  player's colour 1. `CheckNesTiming` in the demo, the message tests and the scripted game (NTSC and PAL) shows every
  PPU write in vblank. The split waits are bounded (`SPLIT_TRIES`). The marker (sprite 0, lines 16-31, behind the
  background) is on the HUD's E at `hud_column(5) * 8`; objects start at line 24 or later, in the empty row 3.
- **The messages** (`video.show_text`, `centred`, `restore_tiles`): `v = camera + 124` is the screen's centre plus 4 in
  playfield pixels, so `(v - 4n) >> 3` is the column nearest centring n characters, within 4 pixels. The shared callers
  give each row's lines in order (GALAXY nn alone, re-sent each frame; GALAXY CLEAR on row 10 then TIME BONUS and its
  value on row 12; GAME OVER on row 10 then HIGH SCORE and its score on row 13), so the "last line" join covers every
  case. `centred` moves the camera to the player before the first line and `move_camera` keeps it while `text_rows` is
  non-zero; `restore_tiles` redraws at the shift the text had. The tests cover both walls and the eight camera places
  between two columns (scrolls -8, 24-31, 72), offsets within -4 to 4, the camera still, and every tile the map's after
  GALAXY nn; GAME OVER at both walls and in the middle.
- **The markers** (`sprites.add_markers`): an object off the left when its frame's right edge is at or left of the
  screen's (`px + 24 <= camera`, or x wrapped negative), off the right when its left edge is at or past the screen's
  right; a star column off-screen when its middle is. The `u8` sums in the star loops stay below 256 for the camera's
  range. Hidden stars during GALAXY nn are off the map (`hide_for_reveal`), so they get no marker. The left marker at x
  0 is shown (`render_on` sets `SHOW_LEFT_SPRITES`). The test checks all three kinds on each side and that the markers
  come after the objects.
- **The HUD** (`hud_column`): SCORE 0-4, digits 6-13, DEMO 15-18, PAUSED 17-22 (cleared by `hud_clear(18, 6)`), the
  invincibility 19-20, the time 23-25, the multiplier 27-28, the lives 30-31; columns that share a place (C64 0 and 1,
  23-25 and 26-28, 35-39) are not used by two fields at once. Nametable row 2 is lines 16-23.
- **`score.tern`:** the same as the shared file but for the three adds and `bcd_carry`
  (`Galaxy_stars_score_on_the_nes_is_the_shared_one_but_its_bcd_adds`). `digit_add` is right for every pair of BCD
  digits with a carry in (at most 9 + 9 + 1 per nibble). Without decimal mode the shared file's `php`/`sei` is not
  needed.
- **Startup state:** the startup code clears the NES's RAM and the board's (`Ines`, `RamCleared`), so `started`,
  `split`, `owed` and the fixed-address `tilemap.tiles` and `explode.cover` start at zero.
- **In Mesen** (`mesen-shot.ps1`, frames 2,200 and 2,700 of the demo): the HUD whole at the top, the playfield
  scrolled, yellow star markers on the left edge and a cyan quasar arrow at the left at its height. The HUD's fields
  reach x 0 and x 255; the decision asks only for the top and bottom 8 lines, but the developer may want to judge the
  side edges too when looking at the HUD.
- **Provisional choices** (`docs/status.md`): the colours, the markers' look and place, the HUD's columns, the pages'
  wording, and question 213 (the NES copy of `score.tern`). All are front-end or file choices, cheap to undo; none
  needs to become blocking.
- **Methods:** none over 100 lines in the new Tern or C#.

## Done when

- [x] Galaxy Stars builds for the NES (MMC1, 32 KB; the logic's variables fit, in the board's RAM).
- [x] Its known results in the test suite's emulator: `expected/nes-frame-2700.txt`
  (`Galaxy_stars_plays_its_demo_on_the_nes_to_its_known_result`), with the title and the pages ported.
- [x] Its known result in Mesen with `TERN_REAL=1`: `Galaxy_stars_shows_its_scoring_page_in_mesen` passed here.
- [x] The playfield scrolls (two nametables, 16-pixel tiles, the camera on the player and clamped, the HUD still by a
  sprite 0 split).
- [x] Markers for off-screen hostiles, the quasar and stars, giving way first; tested on each side.
- [x] The centre messages centred on the screen within 4 pixels, the camera still, the tiles back after; tested at
  both walls and in the middle.
- [x] The HUD whole within the 256 pixels and out of the top and bottom 8 lines; tested.
- [x] 50 ticks a second at 60 Hz and at 50 Hz; tested.
- [ ] The developer has approved the markers, the messages and the HUD in Mesen: waiting (`docs/status.md`).
- [x] Its `README` and `gaps.md` are updated (the NES line; "The NES front end"; gap 36).
- [x] The C64, Atari and Apple II builds and smashy smashy are unchanged (no diff in their sources or the shared
  modules).
