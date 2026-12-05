# Review: Galaxy Stars on the Atari (`v1-galaxy-atari`)

Branch `v1-galaxy-atari` (10 commits, `6787675`..`6a0cbcb`, from `main` at `8083b45`). Roadmap V1, "Then Galaxy
Stars on the Atari, the Apple II and the NES": the Atari batch, "each front end using what its machine does well",
after first checking that the logic's variables fit.

## Verdict

Verdict: ready

- The game is built for the Atari from the same shared modules. Every shared file is a 100% rename except
  `main.tern` (one comment line) and `assets.tern` (moved from `src/c64/`, its comment changed), so the game's
  rules are unchanged. The C64 known result (`expected/frame-3000.txt`) is untouched and still passes.
- The Atari front end (`src/atari/`: `video`, `sprites`, `input`, `sound`, `title`, `pages`) uses the machine's
  own hardware: a display list of its own with a mode 2 HUD and 24 rows of mode 4, character sets switched per row
  by DLI, player-missile graphics reused down the screen with the missiles as a fifth player, POKEY sound, and an
  immediate VBI that counts owed ticks and runs at 50 ticks a second on NTSC as well (as smashy smashy's).
- The variables fit: code and data from `$2000`, variables up to `$A449`, the tile map and cover count at
  `$BA00`/`$BB00`, under the OS screen at `$BC20`. ANTIC's alignment needs are met and tested, except the HUD row
  (suggestion 1).
- `dotnet test` on the branch (coding worktree at `6a0cbcb`): 12,264 passed, 13 skipped (`TERN_COMPARE` and the
  twelve `TERN_REAL` checks), 0 failed. I ran `Galaxy_stars_shows_its_scoring_page_in_altirra` with
  `TERN_REAL=1`: it passed (36 s). I also booted the build on an 800XL (NTSC, 64 KB, AltirraOS, `/nobasic`) and took
  a shot at 48 s: the demo plays, with the HUD, stars, specks, the player and a hostile drawn correctly.
- No compiler, library or benchmark change, so there are no listing or benchmark checks to do. No new language gaps
  (`gaps.md`, steps 1-6).

## Findings

### 1. The HUD row's memory is not kept inside one 4 KB block (suggestion)

`validation/all/galaxy-stars/src/atari/video.tern:50-54`: the comment says "The HUD row, and the 24 playfield rows
of 40 (screen rows 1-24), inside one 1 KB block, so never across a 4 KB boundary". But `hud` is a plain
`var hud: [u8; 40]` with no alignment. Only `screen` is aligned (`@ align(1024)`). In this build `hud` is at
`$9DD8`, which is safe. But ANTIC's memory scan counter wraps at a 4 KB boundary within a line. So if a later
change to the variables moved `hud` to `$xFD9`-`$xFFF` (for example to `$AFE8`), the HUD's right end would show
bytes from `$A000` instead, and nothing would catch it: `Galaxy_stars_builds_for_the_atari`
(`ValidationTests.GalaxyAtari.cs:27-28`) checks `screen` and `dlist` but not `hud`. Fix: give `hud` an alignment
(for example `@ align(64)`) or add it to the test's 4 KB check, and make the comment match.

### 2. The README does not say that BASIC must be off (suggestion)

`validation/all/galaxy-stars/README.md`, the Atari line, says "for an 800 with 48 KB or an XL/XE". The build puts
variables up to `$A449` and the tile map at `$BA00`, which is BASIC's ROM area when BASIC is enabled. That is
the default on an XL/XE, and on an 800 with the BASIC cartridge in. The suite's Altirra runs pass `/nobasic`
(`ValidationTests.cs:481`). smashy smashy's README says it ("BASIC must be off: the game uses the RAM under it (on
an XL/XE, hold Option while booting; in Altirra, `/nobasic`)"). Galaxy Stars' README should say the same, since a
user who boots it on an XL without holding Option gets a broken game.

## Provisional choices

The status lists these front-end choices as provisional: star colours as the inverse bit, hostiles `$34`, the
fifth player in PF3, orange specks, Esc to pause, `TILES_AT`/`COVER_AT` at `$BA00`/`$BB00`, 4 title fliers and white
page titles. Each one is a constant or a few lines in `src/atari/`, and none of them affects the shared logic or
the compiler. All are cheap to undo, so none needs to become blocking.

## Earlier reviews

This branch had no earlier review.

## "Done when" (roadmap V1; the Atari batch of Galaxy Stars)

- [x] First checks that the logic's variables fit: `gaps.md` step 1, and the build's labels (variables to
      `$A449`, tile map and cover at `$BA00`/`$BB00`).
- [x] The front end uses what the machine does well: display list and DLIs, character sets per row, multiplexed
      player-missile graphics, POKEY, its own immediate VBI with owed ticks and 50 Hz on NTSC.
- [x] Builds (no warnings, `Galaxy_stars_builds_for_the_atari`).
- [x] Known result in the test suite's emulator: `expected/atari-frame-2400.txt`
      (`Galaxy_stars_plays_its_demo_on_the_atari`), plus the character-set and sprite-placement tests.
- [x] Known result on its emulator with `TERN_REAL=1`: `Galaxy_stars_shows_its_scoring_page_in_altirra` (800,
      48 KB, PAL), run and passing in this review. The 800XL/NTSC run was checked by hand (status, and this
      review's shot).
- [x] Frame time measured (`gaps.md` step 4): no overruns in Altirra on PAL or NTSC, so nothing to cut.
- [x] The C64 build and its known result are unchanged.
- [x] Gaps logged: no new language gap; the one bug found (a sprite below the playfield) is fixed and has a test.
- [x] No license check needed (the developer's own game).
