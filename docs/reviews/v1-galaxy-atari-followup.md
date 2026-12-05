# Follow-up review: Galaxy Stars on the Atari (`v1-galaxy-atari`)

Branch `v1-galaxy-atari` at `148c975`: since the first review (`docs/reviews/v1-galaxy-atari.md`, at `6a0cbcb`)
one merge of `main` (`e7b975a`, which brings in only the first review's file) and one commit for the review's two
suggestions (`148c975`).

## Verdict

Verdict: ready

- Both suggestions of the first review are dealt with (below). The commit touches one test, one comment, the
  README and the status; no game code or compiler code changed, so the build and its known results are the ones
  the first review checked.
- `dotnet test` on the branch (coding worktree at `148c975`): 12,264 passed, 13 skipped (`TERN_COMPARE` and the
  twelve `TERN_REAL` checks), 0 failed.
- The status says aligning `hud` was tried first and changed the demo's frame-2400 result by one sprite a frame
  apart. That is expected: moving variables changes page crossings and so cycle counts, and the harness's
  `AtariChips` VBI counts owed ticks against real time. Taking the test check instead keeps the reviewed build.

## Findings

None.

## Earlier reviews

The first review had no must-fix items. Its suggestions:

1. The HUD row's 4 KB boundary not guarded: fixed. `Galaxy_stars_builds_for_the_atari`
   (`ValidationTests.GalaxyAtari.cs:29-30`) now checks that `video.hud` and its 39 following bytes are in one 4 KB
   block, and the comment in `src/atari/video.tern:60-62` no longer says the HUD row is aligned; it names the test.
2. The README not saying BASIC must be off: fixed. The Atari line says "BASIC must be off: the game uses the RAM
   under it (on an XL/XE, hold Option while booting; in Altirra, `/nobasic`)", as smashy smashy's.

## Provisional choices

Unchanged from the first review (front-end constants and layout in `src/atari/`), all cheap to undo; none needs
to become blocking.

## "Done when" (roadmap V1; the Atari batch of Galaxy Stars)

- [x] First checks that the logic's variables fit (first review).
- [x] The front end uses what the machine does well (first review).
- [x] Builds with no warnings, and the aligned memory, now including the HUD row, is checked
      (`Galaxy_stars_builds_for_the_atari`).
- [x] Known result in the test suite's emulator: `expected/atari-frame-2400.txt`, unchanged.
- [x] Known result on its emulator with `TERN_REAL=1` (run in the first review; no game change since).
- [x] Frame time measured; nothing to cut.
- [x] The C64 build and its known result are unchanged.
- [x] Gaps logged; no new language gap.
- [x] No license check needed (the developer's own game).
