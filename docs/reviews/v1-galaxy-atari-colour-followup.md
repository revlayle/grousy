# Review: V1, Galaxy Stars' Atari colour in ANTIC mode 4 (the test), follow-up

Branch `v1-galaxy-atari-colour` at `0b7b33c`: since the first review (`v1-galaxy-atari-colour.md`, verdict ready),
a merge of `main` (`c9275d3`, which brings only that review file) and one commit for the review's two suggestions
(`0b7b33c`). Reviewed 2026-12-05.

## Verdict

Verdict: ready

Both suggestions of the first review are done, and the commit changes only `docs/status.md`,
`validation/all/galaxy-stars/README.md` and `validation/all/galaxy-stars/gaps.md` (no code). The whole branch
still touches only those three files, so smashy smashy and the C64, Apple II and NES builds of Galaxy Stars stay
unchanged. `dotnet test` on the branch (in `../6502-language-dev`) passes: 12,264 compiler tests (13 skipped) and
50 CPU tests.

Earlier review, item by item:

1. README frame-time sentence and `gaps.md`'s "Nothing to cut": fixed. `README.md:28-30` now limits "no tick ran
   past a VBI" to the scripted game and the demo in the early galaxies, and names galaxy 21's late ticks (13 in
   150 s on an 800 PAL, 76 on an 800XL NTSC). These match the `T-m-demo` rows of the frame-time table
   (`gaps.md:1240`, `gaps.md:1242`). `gaps.md:1164-1166` qualifies "Nothing to cut" the same way and points to the
   colour test's section.
2. Scratch code outside the repository: fixed. `status.md` says the folder must be checked before the front-end
   session starts, and lists the files that differ from the game. I checked the list against
   `C:\game-dev\galaxy-colour\scratch\src` by comparing every file with the game's source: `cfg.tern` is new;
   `main.tern`, `demo.tern`, `atari/video.tern`, `atari/sprites.tern`, `atari/title.tern` and `atari/pages.tern`
   differ; `atari/input.tern` and `atari/sound.tern` are the same. The list in `status.md` is exact.
   `calib/calib.tern` is there.

## Findings

None.

## Done when (roadmap)

Unchanged from the first review. The test step is complete, and the rest waits for the developer's choice by
design:

- [ ] The developer has approved the pictures: waiting, by design.
- [ ] Galaxy Stars builds and gives its known results in the test suite's emulator and in Altirra (`TERN_REAL=1`),
  PAL and NTSC, with the chosen colours: the front-end step, after the choice.
- [ ] `README`, `gaps.md` and the skill's page updated: `gaps.md` has the test's findings. The README's
  frame-time sentence is corrected; the README's colour text and the skill's page come after the choice.
- [x] smashy smashy and the C64, Apple II and NES builds of Galaxy Stars are unchanged.

## Provisional choices

None marked in `status.md`; no new questions.
