# Review: V1, Galaxy Stars' Atari multicolour HUD and fixes, follow-up 2 (`v1-galaxy-atari-hud`)

Reviewed 2026-12-06, branch at `cc57856`. Since the first follow-up (`v1-galaxy-atari-hud-followup.md`, at `c2ec998`, ready): one commit, `cc57856`, the developer's change to SCORING after approving the HUD and its icons: the supernova star tile and the hostile sprite on the same column as the three 2-character icons below them.

## Verdict

Verdict: ready

The change is small, correct and confined to `atari/pages.tern`, the two SCORING shots and `docs/status.md`. `dotnet test` in `../6502-language-dev` on `cc57856`: 12,267 compiler tests passed, 14 skipped (`TERN_COMPARE` and the `TERN_REAL` checks), 0 failed. The HUD's pictures are approved (the developer, 2026-12-06, per `docs/status.md`). One done-when item is left, and only the developer can do it: a look at SCORING's new shots. Merge after that, not before.

## The change

- `put_tile(4, ICON_COL, ...)` moves the supernova tile from columns 3-4 to 4-5, the columns `put_char()` uses for the icons. Rows 4-5, columns 4-5 hold nothing else (text starts at column 9).
- `SCORE_SPR_X = 30`: `sprites.set()` gives `hpos = (30 + 98) >> 1 = 64`, colour clock 16 of the playfield (its left edge is clock 48), so the 8-clock hostile covers clocks 16-23, the same as columns 4-5 (4 clocks a character). Its centre is clock 20, as the comment says. The icons' 5 pixels (clocks 18-22) centre half a clock to the right; whole characters and the sprite's 2-pixel `px` steps cannot do better, as `status.md` item 7 explains.
- HOW TO PLAY keeps `SPR_X` (22), so its three sprites are unchanged.
- The shots (`expected/altirra-800-pal-scoring.png`, `altirra-800xl-ntsc-scoring.png`), looked at here: the tile, the hostile, the hourglass, the small x and the yellow star sit on one column on both machines, the text where it was.
- No stale references: nothing in the `README`, `gaps.md` or the tests names the tile's old columns. The test comment at `ValidationTests.GalaxyAtari.cs:118` already says columns 4-5 for the icons.

## Findings

None.

## Provisional choices

- **Question 212, `hud_set`** (not blocking): unchanged by this commit and still cheap to undo.

## Done when

- [ ] The developer has approved the pictures: the HUD's (PAL and NTSC) are approved (2026-12-06); SCORING's new shots wait for the developer's look (`docs/status.md`, "Waiting").
- [x] Both bugs' tests pass (unchanged since the first review).
- [x] Galaxy Stars builds and gives its known results in the test suite's emulator. Altirra checks with `TERN_REAL=1` passed (PAL, NTSC) with the new shots, per `docs/status.md`; not rerun here.
- [x] Its `README` and `gaps.md` are updated (this commit changes nothing they describe).
- [x] Smashy smashy and the C64, Apple II and NES builds of Galaxy Stars are unchanged: the commit touches only `src/atari/pages.tern`, two Atari shots and `docs/status.md`.
- [x] Roadmap scope: all items done at the earlier reviews; this commit is the developer's requested adjustment.
