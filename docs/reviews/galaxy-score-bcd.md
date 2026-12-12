# Review: Galaxy Stars' score on `bcd` (branch `galaxy-score-bcd`)

Roadmap "Galaxy Stars' score on `bcd`" (decision 2026-12-08, question 213). Reviewed at `beef25d` (3 commits on `main` at `2b453a9`).

Verdict: ready

The shared `score.grousy` now uses `bcd.add` and `bcd.less` on every machine, with no `asm`, and the NES copy is gone. The wrap checks are correct: a 3-byte sum that passed 999999 is below the value added, because the old value was below 10^6. So `add_once` still stops at 999999 and `raise_next` still reports an overflow. `addend.hi` and `every.hi` are 0 by spec 3 (a global struct without an initial value is zeroed at startup, and fields a literal leaves out are 0). The adds no longer turn interrupts off, which is safe by spec 6.3 and what the `bcd` module's header promises.

`dotnet test` on the branch: 12,474 compiler tests passed, 19 skipped.

On the "done when" item "known results unchanged on every machine": the NES and Apple II `expected/` files were rewritten. The reason is the start-up time of `score.init`, not the game. I checked the coding session's claim with a throwaway harness test, not committed. It ran `main`'s and the branch's builds and recorded the game's state (random numbers, player, score, time, galaxy, lives, stars left, demo flag, and the camera on the NES) at every entry to `score.update`, once per tick, from the galaxy's start on:

- **NES:** 1,089 states over 4,000 frames, identical.
- **Apple II (IIe):** 1,496 states over 5,000 frames, identical.

The demo plays the same game, only a few frames earlier. Sampling by frame boundaries instead shows apparent differences, because a frame boundary falls mid-tick on the Apple II. The C64's and the Atari's known results are byte for byte unchanged.

## Findings

1. **Suggestion: `docs/status.md`, "Questions for the spec session" (lines 2022-2028 and 2035-2039).** Decision 2026-12-12 (last bullet of "questions 224-229") says the coding session removes the provisional choice "together with questions 223-229, gap 35 and the answered questions 209-211". The branch removed the provisional choice (now "None open"). It kept questions 223-229 with an **Answered** note added to each, and left 209-211 in place. Remove them, and replace them with a one-line "settled on" note like the existing ones below the list.

## Other checks (no finding)

- **Sizes** (built from both trees with the same compiler): C64 18,605 -> 18,697, Atari 22,466 -> 22,535 (the compiler's report; the `.xex` file adds 12 bytes of headers), Apple II 25,592 -> 25,661. These match `gaps.md` and the README. The README's old Atari figure, 22,468, was stale.
- **Cost:** on the C64 a score event rises from 66 to 231 cycles (two library calls through pointers instead of zero-page `asm`). The worst frames with several kills grow (`hostiles.check_explosions` 3,733 -> 4,004). The average play frame falls (4,727 -> 4,697), and every frame of `compare.py`'s 7 runs is the same as Prog8's. The roadmap expected these numbers to change and asks only that they be recorded, which they are.
- **Tests:** `ValidationTests+GalaxyScore` runs the shared file's own `add_once`, `raise_next` and `add_acc` against C#, with both `bcd` versions (C64 decimal mode, NES tables). The cases cover 0, 999999, the carry through every byte and the wrap. A further test checks that only one `score.grousy` exists and that it has no `asm`. The Apple II II+ scripted-game test now checks that the time ran at some frame of a game, not at frame 3,000. That is weaker but sound: the script is frame-driven, so any timing change plays a different game.
- **Front ends:** the `title`, `game` and `pages` reads of `score.high.*` and `score.bonus.*` keep the hi, mid, lo argument order on all four machines.
- **Provisional choices:** none open on the branch.
- **Earlier reviews:** none for this branch.

## Done when

- [x] One `score.grousy` for all four machines, using `bcd`. `src/nes/score.grousy` is removed, and `Galaxy_stars_has_one_score_module_for_every_machine` checks it.
- [x] Galaxy Stars' known results unchanged on every machine. The C64 and Atari files are unchanged. The NES and Apple II files were rewritten only because the demo starts a few frames earlier; per tick the game is identical, as checked above.
- [x] The new sizes and cycles are in the README and `gaps.md` (section "Galaxy Stars' score on `bcd`"), including the `compare.py` rerun.
