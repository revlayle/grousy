# Follow-up review: V1 batch 5, smashy smashy on the NES

Branch `v1-smashy-nes-game` at `be4bf10`, against `main` at `b84a226` (already merged into the branch). The first
review (`v1-smashy-nes-game.md`) was of `92e2236`. This one covers the changes since then: the decision on question
207 (2026-12-01) and that review's three suggestions. It did not review the rest of the batch again. There is still no
compiler or library change.

## Verdict

Verdict: ready

The first review's must-fix is settled, and the change that its decision asked for is built and tested. The three
suggestions are done. I have no new findings.

What I ran:

- **`dotnet test`** (the coding worktree): 12,091 compiler tests passed and 7 were skipped, and the 50 CPU tests passed
  (run again on their own, since the output I kept did not include them). These are the status's numbers.
- **`ValidationTests` and `SkillTests` without the C64 tests**, with `TERN_TARGET` nes, atari and apple2: 106 passed and
  4 were skipped on each. The status says that since the first review only `SkillTests` and the new tests were run
  on them. I did not run the whole suite on them.
- **The Mesen check** (`TERN_REAL=1`, the tests with "in_mesen" in their name): 3 passed, one of them the SCORING
  check. I did not run the checks in the other emulators.
- **The builds:** the C64's, the Atari's and the Apple II's programs, and `attract.bin`, are byte for byte the same from
  the branch's source and from `main`'s, both built with the branch's compiler. The NES build's figures are those in
  `gaps.md` (12,171, 14,931, 1,533 and 8,108 bytes).
- **The messages in Mesen, apart from the harness** (scratch Lua scripts, not committed). A script pressed Start, set
  the player's x and later set the time to 0. It ran at 60 Hz with x at 0, 154 and 308, and at 50 Hz (a file with
  `(E)` in its name) with x at 0 and 308. I looked at each run's four pictures: before the pause, PAUSED, after the
  pause, and the game over. In all five runs, PAUSED, GAME OVER and HIGH SCORE with its score are in the middle of the
  screen. After the pause I saw no text left and no wrong tile.

My first Mesen runs never stopped by themselves, because of a wrong path in my script. A timeout ended them. Their
results are not used here.

I did not play by hand, listen to the sound, use a real NES, or run a clone in Mesen. I did not repeat the status's
deliberate breaks of the code.

## The first review's findings

1. **Must fix, question 207's scrolling playfield: settled.** The decision keeps it as built. It also centres PAUSED
   and the game over's lines on the screen, which `021ba82` does (below). `docs/status.md` lists 207 as settled.
2. **Suggestion, the skill's `float` row: done.** It says that `dec` is wrong on the NES, and names `nes.md`.
3. **Suggestion, the README's "single-screen": done.** Near its start, it says that the NES's screen scrolls across
   the level.
4. **Suggestion, the 12 colour bands: done.** `nes.md` says 12 at most, one fewer for each palette also used for
   text, and that the title has 10, with white in two palettes. `title.tern` agrees (`BANDS`, and the comment on
   `row_palette`).

## Findings

None.

## Provisional choices

- **207** is settled, and nothing in it is provisional now.
- **206** (the decimal workaround) is unchanged and does not block, as the first review said. The library gives wrong
  results with no error, so it should still be fixed before the release.
- **205** is from the previous milestone, and this branch does not change it.

## Checked and correct

Read in the source unless it says otherwise:

- **The shift** (`video.center_line`): the camera is 0 to 80 and the scroll is the camera less 8. I worked out the
  nearest column for both kinds of line, with the division rounded down. Even lines (PAUSED) need
  (camera + 4) / 8 - 5. Odd lines (GAME OVER, 9 characters, and HIGH SCORE with its score, 17) are centred half a
  character left of the playfield's centre and need (camera + 8) / 8 - 5. The code does both, so the text is at most 4
  pixels off. The shift is -5 to 5 for an even line and -4 to 6 for an odd one. A negative shift wraps in `u8`, and so
  does adding it, so the column is right. Every line stays inside the 40 columns.
- **The camera:** `center_line()` calls `move_camera()`, since the player can move in the last tick after `render()`.
  The handler uses its own copies of the scroll and not `camera`, so this change cannot reach the screen before
  `render()` sets them with the sprites. The player does not move in `pause()` or `game_over()`.
- **The tiles after a pause:** `restore_tiles()` runs before `center_end()`, so it redraws the cells where the text
  was drawn. Then `show_target()` draws the fast-fall target's highlight again, which the text may have covered.
- **Leaving the shift set:** `pause()` and `game_over()` both call `center_end()`, and no path skips it. `shift` is a
  global with no initial value, so it starts at 0. READY? and the level complete text are drawn with 0, as decided.
- **The digits:** `message_score()` adds the shift once and passes the sum to `put_digits()`, which does not add it.
- **The tests:** 10 places for the player (both walls, and 8 in a row around the middle), at 60 and 50 Hz. The tests
  get the text's place from the PPU's nametables and the last whole frame's scroll, not from `shift`. The PAUSED test
  checks that only the cells under the text differ from the map, that none does after the pause, and that `shift` is
  then 0. Its row of the map has no empty cell, so a tile that is not restored is seen. The game over test has the
  player running as the time runs out, and checks READY?'s column in every game. Both check the PPU's timing.
- **Simplicity:** two small hooks, empty inline functions on the other three machines. `gaps.md` says why a call that
  returns the column was not used. I did not build that version.

## Done when

The batch has no "done when" list of its own. These are the roadmap's items for it. The ones marked "first review"
were checked there and not again here, beyond the tests above:

- [x] Its own main file names the board and places the banked modules (first review)
- [x] `mmc1`, with the variables that do not fit in the NES's own RAM in its 8 KB (first review; the RAM figures are
      the same)
- [x] The playfield at its full size in two nametables, scrolled with the player, with the HUD kept still by a
      sprite 0 split (the decision on 207; as built at the first review, and seen in Mesen)
- [x] PAUSED and the game over's lines as background text, centred on the screen to within 4 pixels
- [x] The other three machines' builds unchanged
- [x] Tests with the player at both walls and in the middle that check the text's place, and that every tile is back
      after a pause
- [x] READY? and the level complete text stay centred on the playfield (a test checks READY?'s column; the level
      complete text was checked in the source)
- [x] Platforms as background tiles; the player, the enemies and the popups as 8 x 16 sprites; tile changes queued
      for vblank; the shake through the scroll register (first review)
- [x] The APU for the sound effects (first review; the decision says that the developer found no problems and was
      asked about the sound)
- [x] 50 ticks a second at 60 Hz too, and a counted number of rebuild steps per tick (first review)
- [x] No change to the rules of the game: since the first review, `game.tern` has only the calls of the two hooks and
      a constant
- [x] The known results and the Mesen screenshot (the tests pass, and the files in `expected/` did not change)
- [x] The complete example: the README, the gap log and the skill's NES page are up to date with the decision
