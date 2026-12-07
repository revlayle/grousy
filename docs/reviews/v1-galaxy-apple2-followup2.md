# Review: V1, Galaxy Stars on the Apple II, follow-up 2 (`v1-galaxy-apple2`)

Reviewed 2026-12-06, branch at `9e4c608` (`main` merged at `3c00c4e`), three commits since the follow-up review
(`docs/reviews/v1-galaxy-apple2-followup.md`, ready, no findings): the developer's AppleWin findings (`docs/status.md`
item 8).

## Verdict

Verdict: ready

- The earlier reviews have no open items: the first review's three suggestions were fixed before the follow-up,
  and the follow-up had no findings.
- The developer's four findings are handled as `docs/status.md` item 8 says: the pages' stars beside their lines in
  the icons' column (`video.page_star`), the player white, and the game's messages in front of the sprites
  (`keep_msg`/`msg_over`), with two new tests.
- `dotnet test` on the branch (in `../6502-language-dev`): 12,277 compiler tests passed, 15 skipped (`TERN_COMPARE`
  and the `TERN_REAL` checks), 0 failed; 50 CPU tests passed.
- A CLI build of `src/apple2/main.tern` gives a 25,592-byte system file, as the README, `gaps.md` and status say.
- Still no compiler, library, shared-module or other front-end change: `git diff main...v1-galaxy-apple2` on `src`,
  `examples`, `validation/all/galaxy-stars/src/*.tern`, `src/c64` and `src/atari` is empty.
- No new findings.

## What was checked

- **`page_star`** (`video.tern`): the tile's two 7-pixel bytes shifted left by 4 pixels into byte columns 3-5
  (`a << 3`, `a >> 4 | b << 3`, `b >> 4`) put the 14 pixels at 24-37. A 4-pixel step keeps each pixel's column
  parity, so the colours stay the same; the palette bit is set on all three bytes, as `set_tile` does. It writes both
  pages and leaves `look`/`tint` alone. The pages' sprites are at fixed lines that do not cross the star's rows, so
  nothing erases it. The known result's tint row 2 lost its stale `03` because the pages no longer call `set_tile(2, 2)`.
- **Messages in front:** `keep_msg` is skipped on the HUD row (row 0, which returns before it) and while
  `logic == PAGE_LOGIC` (the title and the pages set it after `clear_screen`). That leaves GALAXY CLEAR's three
  messages, GAME OVER's three and the galaxy number, so at most 4 are ever kept, which is `MSGS`. The `msgs` count
  goes up only when a free entry is taken and down for each entry `restore_tiles` frees. `clear_screen` and
  `draw_playfield` reset it. In `sprites.erase`, `msg_over` covers the whole tiles' byte columns
  (`c << 1..(last << 1) + 1`) on exactly the lines the erase put back. In `draw`, it covers the object's 4 bytes. Both
  draw on `back`, the page not on show. The clipping (`c0`/`c1`) and the glyph pointer
  (`msg_glyphs + m * 16 - msg_col`) are right for the messages' columns. Play pays one `msgs != 0` test per object
  erased or drawn.
- **Tests:** `Galaxy_stars_draws_galaxy_clear_over_the_sprites_on_the_apple2` moves an object across both text rows
  (lines 83-100 against rows 10 and 12 at lines 83-89 and 97-103) for 60 frames and compares the shown page's text
  bytes. `Galaxy_stars_draws_the_player_white_on_the_apple2` checks the tints. The ticks test now keeps 833 of 833
  ticks, after the extra `poll()` in `draw_changed`.
- **Memory:** 146 bytes are left below the tile map, and 10 in `$0800-$1FFF`. This is recorded for the developer in
  status and `gaps.md`. It is not a finding for this batch, but the next Apple II change will need the layout looked
  at again.

## Findings

None.

## Done when

Roadmap V1, "Galaxy Stars on the Atari, the Apple II and the NES" (the Apple II batch), and V1's general items,
re-checked:

- [x] The batch first checks that the logic's variables fit: it fits without an overlay (variables `$AD00-$BC6D`,
  146 bytes left below the tile map).
- [x] The front end uses what the machine does well, and the rules of the game are unchanged (the shared modules
  are untouched).
- [x] Builds for `apple2`: 25,592 bytes, no warning.
- [x] Known result in the test suite's emulator: `expected/apple2-frame-3600.txt`, rewritten for the moved timing
  (state line unchanged).
- [x] Screenshot on its emulator with `TERN_REAL=1`: `expected/applewin-iie-scoring.png` was rewritten and looked at,
  per `docs/status.md` (not re-run here).
- [x] `README` and `gaps.md` updated.
- [x] The C64 and Atari builds of Galaxy Stars and smashy smashy are unchanged.
- [x] `dotnet test` passes.
