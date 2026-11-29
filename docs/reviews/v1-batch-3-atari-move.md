# Review: V1 batch 3 (Atari), the move to `examples/smashy-smashy/` and its README

Branch `v1-smashy-atari`, commits `d309fcf`, `6edec58`, `3683d2f` after the merge at `e285f16` (the Atari
batch itself was reviewed in `v1-batch-3-atari-step-1.md`, `-steps-2-5.md`, `-skill.md` and `-skill-followup.md`).
Reviewed 2026-11-29.

Verdict: ready

The move is a pure rename (every `.tern`, data and expected file at 0 lines changed), the tests read the game from
its new place, and no copy is left in `validation/`. The README covers each item the roadmap asks of it. The suite
passes (11,880 compiler tests, 4 skipped: `TERN_COMPARE` and the three `TERN_REAL` checks), and both README build
commands, run from the folder, give the sizes it states (20,995 bytes `.prg`, 22,084 `.xex`). No compiler change, so
no benchmark, listing or spec 11 check applies. Two small suggestions.

## Findings

1. **Suggestion.** `examples/smashy-smashy/gaps.md:237` still says "Kept in this copy (`validation/c64/smashy-smashy/`;
   the batch works here ...)". It is a dated log entry, so the path was true when written, but someone reading the
   example's own gap log is sent to a folder that no longer exists. A short note at the top of the file, or "(since
   moved to `examples/smashy-smashy/`)" after the path, would fix it. (`docs/decisions.md:1203` names the old path
   too; that is the spec session's file and a historical record, so leave it.)

2. **Suggestion.** `tests/Tern.Compiler.Tests/Programs/ValidationTests.cs:554-563`: `FindExample` repeats
   `FindValidation`'s loop line for line, with a different relative path. One helper that takes the relative path
   (`FindAbove("examples", name)` / `FindAbove("validation", platform, name)`) would keep a single copy of the
   search. Small; do it only if it reads better.

Not findings:
- `.gitignore` does not cover the README's build outputs in `examples/smashy-smashy/`; the branch raised it as
  question 193 (a), since `.gitignore` is the spec session's file. Question 193 (b), the guide naming the folder,
  is also the spec session's.
- The status line "Changes only `validation/`, ..." under **Branch** describes the batch before the move; the
  **Where the work is** line right after it gives the new place, so it does not mislead.
- C64 `input.F1` is read but used by nothing in the game; the README's controls table rightly leaves it out.

## Checked

- `git diff main...v1-smashy-atari`: 35 files; every moved file at 100% similarity; `validation/c64/smashy-smashy/`
  gone; Galaxy Stars still in `validation/c64/` and still found with `FindValidation`.
- No other reference to `validation/c64/smashy-smashy` in code, tests, the skill or the guide (`git grep`).
- `atari.md` section 5 names `examples/smashy-smashy/`; `SkillTests` pass.
- README against the code: controls (fire jumps, held for higher; down in the air fast-falls; Run/Stop on the C64,
  Esc on the Atari from KBCODE `$1C`, pause), joystick ports (C64 port 2, Atari STICK0/STRIG0), the module lists of
  each front end, the expected files and their names, `LICENSE` (MIT) present.
- Builds from the folder: `.prg` 20,995 and `.xex` 22,084 bytes, with `.lst`, `.lines`, `.vs` and `.lbl` written
  next to them, as the README says.

## Roadmap checklist (V1, "A complete example in this repository")

- [x] `examples/smashy-smashy/`, the shared modules and one platform folder per machine (C64 and Atari so far).
- [x] A README that says how to build and run each version (the `tern` command, the emulator, the controls).
- [x] The art in the form the build reads (`data/chars.bin`, `data/sprites.bin`); the art tools stay in the game's
      repository.
- [x] Its known-result checks read it from there; `validation/` holds no second copy.
- [x] The README gives its history and license (designed by the developer, written with Claude in Prog8, ported
      to Tern from the `tern` skill; MIT; placeholder art).
- [ ] The suite builds it for all four targets: C64 and Atari now; the Apple II and NES batches add theirs.
- [ ] The guide's worked example of a program for several machines: the guide does not name it yet
      (question 193 (b), the spec session).
- [ ] The cross-machine known result (question 189): waits for the Apple II batch, as `docs/status.md` says.

The open items belong to later batches or to the spec session, not to this branch.
