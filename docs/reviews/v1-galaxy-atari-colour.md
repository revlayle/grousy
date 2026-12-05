# Review: V1, Galaxy Stars' Atari colour in ANTIC mode 4 (the test)

Branch `v1-galaxy-atari-colour` (one commit, `29976e8`, from `main` at `ee786f5`). Reviewed 2026-12-05.

## Verdict

Verdict: ready

The branch does the part of the milestone that comes first: the test with scratch builds that are not committed
(roadmap: "A test first ... The developer decides from the pictures what goes into the game. Findings in
`gaps.md`."). It changes only `validation/all/galaxy-stars/gaps.md` (a new section) and `docs/status.md`; no
compiler, library, test or game file changes, so smashy smashy and the C64, Apple II and NES builds of Galaxy Stars
are unchanged by construction. `dotnet test` on the branch (in `../6502-language-dev`) passes: 12,264 compiler
tests (13 skipped) and 50 CPU tests, as `status.md` says.

The scratch folder `C:\game-dev\galaxy-colour\` exists as `gaps.md` and `status.md` describe it: `README.txt`,
`build.sh`, `shoot.ps1`, `scratch/` (the game copy with `cfg.tern`), `chart/`, `calib/`, `out/`, `measure/` and
`pictures/` with every build named in `gaps.md` on both machines (800 PAL and 800XL NTSC), next to `T-demo` and
`today`. Spot checks:

- `800-pal-T-demo-12.png` against `800-pal-RC-demo-12.png`: today's screen is orange, yellow and white; the row
  palette shows white, yellow, purple, green and blue stars in the same scene, as `gaps.md` says.
- `800xl-ntsc-all-9.png`: the title's gradient (GALAXY yellow to pink, STARS cyan to purple) shows cleanly.
- The DLI head in the scratch `video.tern` (`dli_fast`): `pha`, `stx zp`, `lda zp`, `ldx zp` before the stores,
  12 cycles, as stated; an `interrupt fn`'s `cld` and three saves are 2 + 3 x 5 = 15 cycles, as stated.
- Today's `COLOR_OWN` is `$1C` in `src/atari/video.tern:33`, which `gaps.md` names as why the PAL game looks orange.
- The tick counts are consistent with a 50 Hz game for 150 s (about 7,500 ticks): 7,392 today, 6,040 with the row
  palette on NTSC, the 18% loss `gaps.md` gives.

The rest of the milestone (the front end, `expected/` and Altirra shots, README, the skill's page) waits for the
developer's choice by design, so the "done when" list is not met yet and is not expected to be on this branch.

## Findings

1. **Suggestion.** `validation/all/galaxy-stars/README.md:28` says "in Altirra no tick ran past a VBI on PAL or
   NTSC". The new measurements in `gaps.md` show today's game running late in galaxy 21 (13 times in 150 s on an
   800 PAL, 76 on an 800XL NTSC); step 4 measured only lighter galaxies. The README's sentence is now wrong for the
   heaviest galaxies. Narrow it to what was measured (the scripted game and the demo in the early galaxies) and
   name galaxy 21's late ticks, or leave it to the front-end batch, which rewrites the README's numbers anyway; in
   that case say so in `status.md`'s notes for the front-end session so it is not missed. The same holds for
   `gaps.md:1165`'s "Nothing to cut", which the new section qualifies only in passing ("today's code is late there
   too").

2. **Suggestion.** `gaps.md`'s new section and `status.md` point to `C:\game-dev\galaxy-colour\` for the scratch
   code the front-end session is told to reuse ("the scratch `video.tern` holds working code for each choice").
   That folder is outside any repository and outside backups the project controls. Since the front end depends on
   it (the DLI split, the row rebuild, the per-standard colour tables), name in `status.md` the few files the next
   session needs (`scratch/src/atari/video.tern`, `scratch/src/cfg.tern`, `calib/calib.tern`) so a lost or cleaned
   folder is noticed early, or keep a copy of the scratch `video.tern` beside the pictures the developer reviews.
   The roadmap says the scratch build is not committed, so it should not go into the repository.

## Done when (roadmap)

- [ ] The developer has approved the pictures: waiting, by design (the pictures are ready in
  `C:\game-dev\galaxy-colour\pictures\`).
- [ ] Galaxy Stars builds and gives its known results in the test suite's emulator and in Altirra with `TERN_REAL=1`
  on PAL and NTSC with the chosen colours: the front-end step, after the choice. Today's game is unchanged and its
  tests pass.
- [ ] `README`, `gaps.md` and the skill's page updated: `gaps.md` has the test's findings (done for this step);
  README and the skill's page come after the choice.
- [x] smashy smashy and the C64, Apple II and NES builds of Galaxy Stars are unchanged (no file outside `gaps.md`
  and `status.md` changes).

Test step items (roadmap, "A test first"):

- [x] Colours spread over PF0-PF3: `S`, `S-demo` pictures, findings 1.
- [x] Palette per character row from the map, with a rule for rows that want more colours than registers; the DLI's
  cycles per row and per frame, its timing next to the multiplexer's and the HUD's DLIs (the `CHBASE` handler), and
  the cost of rebuilding a row: `R-demo` pictures, findings 2.
- [x] Colour cycling on the stars in the VBI: `RC-demo` pictures, findings 3 (about 320 cycles a frame).
- [x] Scan-line gradient on the title only: `all` at 5 and 9 s next to `today`, findings 4.
- [x] Frame time with all of them, in the harness and in Altirra (ticks owed at `wait_frame()`), PAL and NTSC:
  the table in `gaps.md`.
- [x] Colours per video standard picked from charts (`chart/`).
- [x] No compiler or library change; no new language gap (two Atari findings recorded for the skill's page).

## Provisional choices

None marked in `status.md`; no new questions.
