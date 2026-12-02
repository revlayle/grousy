# Review: V1, Atari treasure colours, a test

Branch `v1-atari-treasure-colours` (`d365d37`..`6c66ee7`), from `main` at `d242ed1`. Reviewed 2026-12-02.

Verdict: ready

The branch does what the roadmap asks of this test and nothing more: the only changes are a new section at the end
of `examples/smashy-smashy/gaps.md` and the status notes. No compiler, library, test or game file changed, so the
game's builds are unchanged. The scratch builds and the 80 pictures are outside the repository, in
`C:\game-dev\treasure-colours\`, with a `README.txt` that names each file. The findings in `gaps.md` match the
pictures I looked at, and the byte and cycle figures match the listings. The last "done when" item, the developer
seeing the pictures, is the developer's step after the merge, as the roadmap intends.

`dotnet test` on the branch (in `../6502-language-dev`): 12,135 compiler tests passed (7 skipped: `TERN_COMPARE`
and the six `TERN_REAL` checks), 50 CPU tests passed; 2 m 41 s.

## What I checked

- **Diff:** `git diff main...v1-atari-treasure-colours` touches only `docs/status.md` and
  `examples/smashy-smashy/gaps.md`.
- **Pictures:** 82 files in `pictures\` (the 80 listed, plus `800-pal-today.png` and `800xl-ntsc-today.png`); none
  is black or empty (the smallest scene picture is 30 KB). Looked at `800-pal-A-nomarks-show`,
  `800xl-ntsc-B-nomarks-show` and `800xl-ntsc-A-marks-level11-13`:
  - set A's five types are told apart in every tier, apart and touching, side by side and stacked;
  - set B's two-tone (gold over silver) and silver with a gold glint are close at a glance on NTSC, as `gaps.md`
    says;
  - red treasures and the red halves of two-tone A in the row right above the floor stay red (the floor's DLI
    changes PF2 only from the floor's rows);
  - on NTSC red is brown, near the bricks', and a red treasure has red marks (level 11), as recorded.
- **Costs**, from `measure\A.lst` against today's game built from this branch (`--target atari`):
  - `video.draw_tile`: `$54EB-$552E`, 68 bytes, today; `$54EB-$5532`, 72 bytes, with `tile_low`. The added
    `sta t` / `ldx t` / `lda tile_low,x` / `sta ch` (13 cycles) replace `lda ch` / `clc` / `adc #2` (7): +6
    cycles a tile, as stated.
  - `pages.put_tile`: 56 bytes today (`$592D-$5964`), 58 with `tile_low` (`$5CF5-$5D2E`).
  - `tile_low`: 31 bytes. Total +37 bytes. 1,440 cycles for `draw_level()` is 240 tiles (20 by 12) at 6.
- **Red costs nothing:** only `tile_char`'s values change (no `| INVERSE`). The only other code that sets the high
  bit on the playfield, `highlight_tile()`, is used for the fast-fall target, which is always a brick
  (`player.tern`: `T_SOLID` or `T_DAMAGED`), so a red treasure is never turned gold by it.
- **Roadmap scope:** nothing that colours a whole row or needs a gap between treasures was tried; the five looks,
  more than one version of silver, dark grey and two-tone, and the choice of type for each look are all there.

## Findings

None.

## Done when

- [ ] The developer has seen the pictures. (After the merge; the pictures are ready in
      `C:\game-dev\treasure-colours\pictures\`, named as `README.txt` describes.)
- [x] The findings are in `gaps.md`: what was tried, the pictures' findings (dark grey on black, red next to bricks
      and enemies, the row above the floor), and the bytes and cycles of the best version, tile drawing included.
- [x] The game's builds are unchanged (no source file changed).

Roadmap items within the test:

- [x] The five looks of a tier, with more than one version where it helps (sets A and B), and a type for each look.
- [x] Pictures on an 800 (PAL) and an 800XL (NTSC), with and without marks, next to today's game: five types 3
      columns apart; all five touching, side by side and stacked; real levels (1 and 11) among bricks, enemies and
      the floor, with the row above the floor checked; the SCORING page.
- [x] The pictures are kept outside the repository.
