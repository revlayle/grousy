# Review: V1 batch 4, smashy smashy on the Apple II, the second follow-up's suggestions

Branch `v1-smashy-apple2` at `40c5ded`, against `main` at `d2e3702`: the six commits after the merge `80f461b`, for
the nine suggestions of `v1-batch-4-apple2-followup2.md`. They add three polls and change the noise in the game.
They also change `RunScript`, the tests, the skill's `apple2.md`, `gaps.md`, the `README` and the status. No compiler
or library code changed. Roadmap V1 (Apple II); decisions 2026-11-22 and 2026-11-29 (question 195).

## Verdict

Verdict: ready

There are no must-fix items. All nine suggestions are done, but the new noise has not been heard. There is one new
suggestion: a place where the game goes a long time between polls.

What I ran:

- **`dotnet test`** (the coding worktree): 11,912 compiler tests passed and 6 skipped, as the status says. I looked
  only at the end of the output, so I do not give a count for the CPU tests. The branch does not change their code.
- **`ValidationTests` and `SkillTests` without the C64 tests**, with `TERN_TARGET` atari, apple2 and nes: 48 passed
  and 3 skipped on each. I did not run the whole suite on those targets.
- **With `TERN_REAL=1`:** the new `RunScript` test passed. So did the AppleWin check (one run, matched at 30 s, 0.00%
  different). I did not run the VICE and Altirra checks.
- **Builds before and after** (`80f461b` and `40c5ded`): the C64's and the Atari's programs are byte for byte the
  same. The Apple II's went from 22,214 to 22,247 bytes. It has 10 bytes free at the end of `$1FFF` and 358 after
  the variables, as `gaps.md` says.
- **The new game tests with each fix undone** (the Apple II `ValidationTests`): see the table below.
- **Scratch harness runs** of the game and of the page's `game.tern`. They were not committed, and their worktrees
  are removed.

I did not play the game in AppleWin, use a joystick there, or listen to any sound.

## Findings

### 1. Suggestion: picking a respawned enemy's place has no poll in it

`examples/smashy-smashy/src/enemies.tern`, `pick()`; the comment in `apple2/video.tern` above `rdvbl`; `gaps.md`,
"the suggestions"; `docs/status.md` (question 194 and Known limits).

`pick()` makes up to 4 tries (`PICK_WORK`) with no poll between them. A try that fails late, in `spaced()`, can take
about 1,100 cycles. In my runs this gave gaps longer than the 3,538 recorded as the longest in play:

| IIe, 6,000 frames | Longest gap | After a poll in `pick()`'s loop |
|---|---|---|
| Keys, level 20, one pseudo-random script | 3,836 | 3,507 |
| Joystick, level 9, another script | 3,703 | 3,467 |

I traced both gaps: they run from `enemies.pick` through its tries to `place()` and `nav.reset()`. After the change,
the longest gap in both runs is a sound's burst.

Neither gap reaches the limit of 4,550, and I saw no missed blank. From the trace, I estimate that four slow tries
and a placement could take about 4,800 cycles, which is over the limit. I did not make that happen. If it did, the
game would lose at most one tick, so this does not block the merge.

I tried `video.poll()` as the first line of `pick()`'s `while` loop. It adds 3 bytes. The 10 bytes free at the end
of `$1FFF` and the 358 after the variables stay free (the padding before the variables takes the 3). The C64's and
the Atari's builds stay byte for byte the same. I reran only these two scripts with it, not the suite. With this
poll, measure the longest gap again and correct the number in the places listed above. Without it, use 3,836 there.
Either way, the comment's "around its longest decision" does not cover this path.

## The earlier suggestions

1. **The II+'s speeds on the page: done.** I timed the page's `game.tern` on a II+ in ten set-ups, including all 8
   joystick directions. Every number in the new table matches mine.
2. **The delay and the seed: done.** The page says that one long wait cannot count passes, and what to use instead.
   The example has only a new comment, and the page tells the reader to measure the new loop.
3. **The band scroll's colours: done.** Moving by 2 bytes (14 pixels) keeps the colours.
4. **The mask's edge, the palette bit and `-conf`: done.** The advice for each drawing method fits its code.
5. **`RunScript`: done.** An error stops the script and everything it started, then is thrown. The new test prints
   20,000 lines and throws at the second. It took 0.2 s, so the time limit did not cause the result.
6. **The polls: done** for the two places it named: after `input.read()`, and before and after `find_hideout`. Finding
   1 is a different path. The comment has a new number.
7. **The II+'s range: done** in question 194 and `gaps.md`. My runs are just outside it (below).
8. **The joystick's limits: done.** The test uses the game's own `input.read()`, on a IIe and a II+. A second test
   covers the check for a joystick at the start, including up's limit.
9. **The noise: done in the code, not heard.** `noise_at` is a `u8`, so it stays within the ROM page it reads. The
   test compares the times between clicks in 8 bursts. The developer still has to listen to it.

There were no open must-fix items. Those of the first two reviews were already fixed. The changes since then do not
undo them: the tests for the II+'s speed and the random seed still pass.

## Do the tests catch what they are for?

Each change was made alone, and the 25 Apple II tests in `ValidationTests` that run without `TERN_REAL` were run:

| Change | Failed |
|---|---|
| The three new polls removed | both sprite cases: 4,146 cycles (level 1), 4,118 (level 5) |
| Left and up's limit moved by 8 counts (64 to 72) | both limit cases, and the start at 68 |
| Right and down's limit moved by 8 counts (192 to 184) | both limit cases, and the start at 188 |
| The noise's old read (`lda $F900,x`) | the test of the bursts |

No other test failed in any of these runs. `gaps.md` and the status give 4,177 for level 1, where I got 4,146. The
noise change was in my build, but I did not look into the difference. Both are over the test's limit of 4,000. I did
not put the old `RunScript` back: its "did not stop" failure is the coding session's result.

## The game's speed

These runs were 6,000 frames each, without pauses. The scripts were my own, on levels 1, 5, 9, 14 and 20. With the
joystick centred there was one run a level, otherwise four. No run had an index error.

| Machine | Runs | Ticks a second | Longest gap between polls |
|---|---|---|---|
| IIe, joystick | 20 | 48.9 to 49.9 | 3,703 |
| IIe, keys | 20 | 49.9 to 50.1 | 3,836 |
| II+, joystick | 20 | 48.8 to 50.6 | not used there |
| II+, joystick centred | 5 | 51.8 to 52.9 | not used there |

The recorded ranges are 49.1 to 50.0 (IIe with a joystick) and 49.0 to 52.8 (II+). Mine go 0.2 ticks a second below
each and 0.1 above the II+'s. The different scripts could explain that, and "at most about 6% off" in question 194 is
still right. A IIe with a joystick does run a little slow, as the status says. I did not check the reason it gives,
that ticks are dropped when three are already owed. The developer can decide on it with question 194.

## Provisional choices

Questions 194, 196, 197 and 198 are still not blocking, and none is costly to undo. These commits add no provisional
choice. They add numbers to question 194.

## Done when

The roadmap's Apple II items and the parts of V1's "done when" that apply to this batch. The earlier reviews have the
details for the items these commits do not change.

- [x] What fits was measured first, and nav's tables did not need slimming (the build still fits)
- [x] Software sprites, shifted through tables, in plain Tern and measured against assembly
- [x] The lo-res title, and the title and pages as an overlay (loading: question 197)
- [x] The actors jitter and the speaker thumps in place of the shake (in the code; not heard)
- [ ] Speaker sound: built, and the bursts of noise now differ, but no one is recorded as having heard it. The
  developer needs to listen. This does not block the merge, as I know of no fault in the code
- [x] One logic step a tick, whatever the drawing rate (the speeds above; question 194; finding 1)
- [x] The random seed, on both machines
- [x] A counted number of rebuild slices each tick (question 189)
- [x] The Apple II known result in the harness, on a IIe and a II+ (these commits do not change it)
- [x] The AppleWin screenshot check
- [x] The same levels and route tables on the C64, the Atari and the Apple II (the NES comes with its batch)
- [x] The example builds for the Apple II with no warning, and the README gives the build and run steps and the new
  size
- [x] Gaps 6-9 are recorded; a spec session still has to sort them
- [x] The skill's Apple II page, with its corrections
