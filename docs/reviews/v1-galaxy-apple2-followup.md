# Review: V1, Galaxy Stars on the Apple II, follow-up (`v1-galaxy-apple2`)

Reviewed 2026-12-06, branch at `c70509c` (`main` merged at `e5758cb`), four commits since the first review
(`docs/reviews/v1-galaxy-apple2.md`, ready, three suggestions).

## Verdict

Verdict: ready

- All three suggestions of the first review are fixed (below); the first review had no must-fix items.
- `dotnet test` on the branch (in `../6502-language-dev`): 12,275 compiler tests passed, 15 skipped (`TERN_COMPARE`
  and the `TERN_REAL` checks), 0 failed; 50 CPU tests passed.
- A CLI build of `src/apple2/main.tern` gives a 24,830-byte system file, as the README, `gaps.md` and
  `docs/status.md` now say.
- Still no compiler, library, shared-module or other front-end change: `git diff main...v1-galaxy-apple2` on `src`,
  `examples`, `validation/all/galaxy-stars/src/*.tern`, `src/c64` and `src/atari` is empty.
- No new findings.

## Earlier review's items

1. **Fixed** (`d93a67d`). HOW TO PLAY's lines are "MOVE: STICK OR ARROW KEYS" (25 characters) and "FIRE OR OPEN
   APPLE TO BOOST" (27) at column 9; the page's longest line at that column is already 29 ("SUPERNOVA: 3 BUMPS OR 1
   BOOST"), so they fit, and the font has the colon. 20 bytes more.
2. **Fixed** (`1845396`). `Galaxy_stars_keeps_its_ticks_in_play_on_the_apple2(int lines)` passes `iie: true`
   itself.
3. **Fixed** (`634b5d0`). The compile-time art (masks, explosions, specks, font, icons) is in `apple2/art.tern`
   (224 lines); `video.tern` is 807 lines. The references in `video`, `pages` and `title` were all moved to `art.`;
   `docs/status.md` no longer lists the file as a known limitation.

## What else was checked

- The move changed code placement and cycles, which showed that the scripted game's 4-frame fire press could fall
  between the title's reads while the logo builds (every 7 to 9 frames), so the game never started on the IIe. The
  scripted game now holds fire for 12 frames, and the ticks test, which keeps its 4-frame press, now asserts that its
  game is played (`score.time` moved from `$60`), so a missed press can no longer pass that test silently. Both
  changes are sound; the demo's known result is unchanged.
- The title's slow reads are a front-end behaviour, not a regression of this round (the drawing of 8 sprites was
  already longer than a tick); `gaps.md` and `docs/status.md` record it for the developer. Not a finding: a quick tap
  on a real machine may need to be held a little longer while the logo builds.

## Findings

None.

## Done when

Roadmap V1, "Galaxy Stars on the Atari, the Apple II and the NES" (the Apple II batch), and V1's general items, as in
the first review, re-checked:

- [x] The batch first checks that the logic's variables fit: it fits without an overlay (variables to `$B961`, about
  0.9 KB left below the tile map).
- [x] The front end uses what the machine does well, with the rules of the game unchanged (shared modules untouched).
- [x] Builds for `apple2`: 24,830 bytes, no warning.
- [x] Known result in the test suite's emulator: `expected/apple2-frame-3600.txt`, unchanged.
- [x] Screenshot on its emulator with `TERN_REAL=1`: passed again after the art move, per `docs/status.md` (not re-run
  here).
- [x] `README` and `gaps.md` updated.
- [x] The C64 and Atari builds of Galaxy Stars and smashy smashy unchanged.
- [x] `dotnet test` passes.
