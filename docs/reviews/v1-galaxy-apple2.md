# Review: V1, Galaxy Stars on the Apple II (`v1-galaxy-apple2`)

Reviewed 2026-12-06, branch at `ebb3408` (from `main` at `dcab1a3`), six commits. First review of this branch.

## Verdict

Verdict: ready

- The batch's first check is done and recorded: the program fits without the overlay (24,810 bytes in
  `$0800-$1FF2` and `$6000-$A8F6` around both hi-res pages, variables to `$B861`, tile map and cover at
  `$BD00`/`$BE00`, under ProDOS's `$BEFF`). A CLI build of `src/apple2/main.tern` gives a 24,810-byte system file,
  as the README says, with no warning.
- The front end uses what the Apple II does well, as smashy smashy's did: hi-res on both pages, drawn on the page not
  on show; 8 masked software sprites stored once and shifted through tables in plain Tern; the vertical blank polled
  on a IIe/IIgs, ticks estimated on a II+; the speaker for the 9 effects.
- No compiler, library, shared-module or other front-end change: `git diff main...v1-galaxy-apple2` on
  `validation/all/galaxy-stars/src/*.tern`, `src/c64`, `src/atari`, `examples/` and `src/` is empty, so the C64 and
  Atari builds and smashy smashy are unchanged.
- `dotnet test` on the branch (in `../6502-language-dev`): 12,275 passed, 15 skipped (`TERN_COMPARE` and the
  `TERN_REAL` checks), 0 failed.
- Three suggestions below; none blocks the merge.

## What was checked

- `sprites.tern`: `set()`'s x mapping (hi-res pixel `7c + r` made even; `r == 7` carried into the next column; at
  `MAX_X` = 287 the object starts at column 36, so `dst[3]` is column 39, on the line); `MAX_Y` 171 gives a top line
  of 150, and `erase()`'s `line_row`/`line_in` reads stay within their 168 entries (150 + 17); the even/odd colour
  masks swap with the column's parity; `stays`/`moves` for shift 0 put nothing in the next byte.
- `video.tern`: `show()` flips the page and then draws the `late` tiles on the page just taken off; a full `late`
  list draws on the page on show at once (a brief overdraw of a sprite at worst, cosmetic). `poll()`/`wait_frame()`
  are smashy smashy's, reviewed there; the IIc falls to the II+ estimate (`rom_id2 == 0`).
- `input.tern`: on a II+ `key_held` is false, so `$C010`'s floating bit 7 is ignored; the strobe is cleared on
  every read.
- `main.tern`: `main()` and `attract()` match `src/main.tern` apart from one comment word (gap 35 records the copy for
  a spec session).
- Tests: the build (no warning, nothing over the hi-res pages or the placed arrays), the demo on a IIe and a II+,
  the known result, a scripted joystick game on both machines with the emulator's index check, and ticks kept at
  60 and 50 Hz; one `TERN_REAL` AppleWin check (reported passed by the coding session; not re-run here).
- Provisional choices in `docs/status.md`: colours, the HUD's and pages' text, tile placement on the pages, and the
  II+'s `LOGIC`/`DRAWN` estimates. All are front-end constants or tables in `src/apple2/`, cheap to undo; none needs
  to become blocking.

## Findings

1. **Suggestion.** `validation/all/galaxy-stars/src/apple2/pages.tern:25-26`: HOW TO PLAY says "MOVE WITH THE STICK"
   and "FIRE TO BOOST", copied from the C64's page. On the Apple II, a player without a joystick moves with the arrow
   keys and boosts with Open Apple or Solid Apple; the title says "PRESS FIRE OR OPEN APPLE", and the smashy smashy
   controls milestone had the help page name the Apple keys. Case: a IIe in AppleWin with no joystick: the help page
   names no key that works. Fix: e.g. "MOVE: STICK OR ARROW KEYS" and "FIRE OR OPEN APPLE TO BOOST", if they fit
   (column 9, 31 characters).
2. **Suggestion.** `tests/Tern.Compiler.Tests/Programs/ValidationTests.GalaxyApple2.cs:131-134`:
   `Galaxy_stars_keeps_its_ticks_in_play_on_the_apple2(bool iie, int lines)` gets `iie = true` from both
   `InlineData` rows, so the parameter is never false. Drop it (pass `true` to `Apple2Chips`) or name the test's
   machine in its comment only.
3. **Suggestion.** `validation/all/galaxy-stars/src/apple2/video.tern` is 1,026 lines, past the "about 1,000"
   guideline; `docs/status.md` names it. Its compile-time art (the star masks, explosions, specks, font and icons,
   about lines 104-351) would move cleanly into a module of its own (e.g. `apple2/art.tern`), leaving `video` with
   the pages, tiles, HUD and ticks.

Not findings, for the developer (already in `gaps.md` and `docs/status.md`): the 2 of 833 ticks lost at 60 Hz
because the shared logic has no `poll()` (smashy smashy's logic calls an empty inline `video.poll()` on the other
machines); gap 35, the copied `main()`, for a spec session to sort; the speaker effects not yet heard in AppleWin.

## Done when

Roadmap V1, "Galaxy Stars on the Atari, the Apple II and the NES" (the Apple II batch), and V1's general items:

- [x] The batch first checks that the logic's variables fit: it fits without an overlay (`gaps.md`, "The Apple II
  front end"; `Galaxy_stars_builds_for_the_apple2`).
- [x] The front end uses what the machine does well (two hi-res pages, software sprites, the vertical blank, the
  speaker), with the rules of the game unchanged (shared modules untouched).
- [x] Builds for `apple2`: 24,810 bytes, no warning.
- [x] Known result in the test suite's emulator: `expected/apple2-frame-3600.txt`
  (`Galaxy_stars_plays_its_demo_on_the_apple2_to_its_known_result`).
- [x] Screenshot on its emulator with `TERN_REAL=1`: `Galaxy_stars_shows_its_scoring_page_in_applewin` against
  `expected/applewin-iie-scoring.png` (passed in the coding session; checked by hand on a II+ with a language card).
- [x] `README` and `gaps.md` updated; new gap 35 recorded for a spec session to sort.
- [x] The C64 and Atari builds of Galaxy Stars and smashy smashy unchanged (no diff in their sources; their known
  results pass).
- [x] `dotnet test` passes.
