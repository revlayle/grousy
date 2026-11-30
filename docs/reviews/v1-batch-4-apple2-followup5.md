# Review: V1 batch 4, smashy smashy on the Apple II, the space bar after another key

Branch `v1-smashy-apple2` at `a1a7ab1`, against `main` at `a6c2351`: the two commits after the merge `5dee601`,
`49a3190` and `a1a7ab1`. They do the two suggestions in `v1-batch-4-apple2-followup4.md`. They change the Apple II's
`input.tern` and `video.tern`, their tests, the skill's `apple2.md`, `gaps.md`, the `README` and the status. No
compiler or library code changed. Roadmap V1 (Apple II); decisions 2026-11-22 and 2026-11-29 (question 195).

## Verdict

Verdict: ready

Both suggestions are done, and I found nothing new: no must-fix items and no suggestions. The tests catch each part
of the fix that I undid, and the results I repeated match `gaps.md`.

What I ran:

- **`dotnet test`** (the coding worktree): 11,923 compiler tests passed and 6 skipped, and 50 CPU tests passed.
- **`ValidationTests` and `SkillTests` without the C64 tests**, with `TERN_TARGET` atari, apple2 and nes: 59 passed
  and 3 skipped on each. I did not run the whole suite on those targets.
- **With `TERN_REAL=1`:** the AppleWin check (one run, matched at 30 s, 0.00% different). I did not run the VICE and
  Altirra checks, or the `RunScript` test.
- **Builds before and after** (`aec795f` and `a1a7ab1`): the C64's and the Atari's programs are byte for byte the
  same. The Apple II's went from 22,340 to 22,346 bytes. The overlay is 2,053 bytes in both. I did not work out the
  free bytes (46 and 103) or the padding (137) again.
- **Scratch runs:** key sequences in the harness, and each change undone. Nothing was committed, and the scratch
  worktrees are removed.

I did not play the game in AppleWin or on a real keyboard, or listen to any sound.

## Findings

None.

## The earlier suggestions

**1, the space bar after Down or Esc with an arrow held: done.** `read()` starts from `OTHER` when it finds a key,
and left, right and the space bar replace it. It is simpler than the version the last review tried, with no code for
each key.

- **The controls:** `OTHER` is `$80`, which no control uses. `joy |= dir & (LEFT | RIGHT)` keeps it out of `held`
  and `pressed`, and Down is still not kept as a direction.
- **The cost:** from the listings, `lda #$80` / `sta` (4 bytes, 5 cycles) when a key is found, and `and #` (2 bytes,
  2 cycles) in every read. That is the 6 bytes and the "at most 7 cycles" in `gaps.md`. The line in `draw_level()`
  keeps its size.
- **The time between polls:** in the suite's two scripted sprite games, the longest is 3,439 cycles (level 1, keys)
  and 3,445 (level 5, joystick), under their limit of 4,000. They run at 20,429 and 20,810 cycles a tick, inside the
  test's ranges. I did not repeat the last review's 18 pseudo-random runs, so the recorded 3,525 is from before these
  7 cycles. A vertical blank is missed only after 4,550, which is far above that.
- **A II+:** no key stays kept, because a read that takes no key sets `key_dir` to 0. In a scratch run, each press
  gave fire in one read only. In another, presses over READY? and at reads 20 and 40 of play all counted.

**READY?:** the branch chose to set `OTHER` in `draw_level()`, which the last review gave as one of two choices. Its
cost is an extra press from a late repeat of a space bar held alone. `gaps.md` and the status both say so. Without
it, presses of the space bar are lost; with it, the recorded runs had at most one extra press. It is a reasonable
choice, and one line to undo.

I repeated these results on a IIe. The first four rows match `gaps.md`, which says the same of Down.
The last is a new run.

| Keys | Reads that start a press |
|---|---|
| Button 0 starts the game, the space bar is then held, a repeat every 7 reads, the first at read 0 or 5 | 0 |
| The same, the first at read 12 | 0 and 12 |
| The same, the first at read 25 | 0 and 25 |
| Right down all the time, Esc or Down three times, 21 reads apart (presses of Esc or Down) | the first only |
| The space bar starts the game and stays down, the first repeat at read 12, then one every 2 reads | 12 |

The last run shows the cost that the status describes: a space bar held from before play can get a press from a
repeat 10 reads or more after the last press or repeat. Its repeats after that are too close together to count.
`gaps.md` says that such a space bar gives no press "with a repeat every 7 reads", which is the test's case and is
right.

I did not run the limits under "What is left" that `gaps.md` marks as worked out from the code. Esc's problem is
older than the space bar's fixes and is now recorded, also in the skill. An Apple key as fire avoids the space bar's
problems, but not Esc's.

**2, the overlay's size: done.** The README says 2,053 bytes, which matches the build. `gaps.md` has the 66 bytes, and
says that several variables of the overlay are no longer in zero page. It does not give a cause, which was not tested.
The README also has the new program size, 22,346.

**The skill's `apple2.md`** matches the code: what is remembered and when it is forgotten, the start after a time
with no reads, the 10 reads, and Esc's limit. It says that `controls.tern` does not do this. `SkillTests` pass.

There were no open must-fix items. Those of the first two reviews were already fixed, and these commits do not undo
them: the tests for the II+'s speed, the random seed, the AppleWin page and the skill still pass.

## Do the tests catch what they are for?

I made each change alone and ran the 11 test cases chosen by name for the space bar, the two jumps and the arrow over
READY?. All 11 pass on the branch.

| Change | Failed |
|---|---|
| No `OTHER` in the reads | 4: the presses 10 and 40 reads apart, both sequences with a tapped key |
| `draw_level()` sets 0 | 1: the press over READY? |
| `draw_level()` sets nothing | 2: the press over READY?, the arrow over READY? |
| `OTHER` not masked out of the controls | 4: both sequences, the steps, the arrow over READY? |
| No wait between presses | 3: the presses 3 and 9 reads apart, the space bar held over READY? |
| No check of `key_dir` | 2: the presses 10 and 40 reads apart |
| The old game code (`aec795f`) with the new tests | 5: the five cases that `gaps.md` names |

This is what `gaps.md` and the status say. The presses 3 to 40 reads apart also cover an ordinary key (A), and no
other key, where a repeat must never count.

## Provisional choices

Questions 194, 196, 197 and 198 are still not blocking, and none is costly to undo. These commits do not change them.
The controls, with `OTHER` and the choice for READY?, are still provisional. I count them as cheap to undo: they are
only in the Apple II's `input.tern`, apart from one line in its `video.tern`.

## Done when

The roadmap's Apple II items and the parts of V1's "done when" that apply to this batch. The earlier reviews have the
details for the items these commits do not change.

- [x] What fits was measured first, and nav's tables did not need slimming (the build still fits)
- [x] Software sprites, shifted through tables, in plain Tern and measured against assembly
- [x] The lo-res title, and the title and pages as an overlay (2,053 bytes; loading: question 197)
- [x] The actors jitter and the speaker thumps in place of the shake (in the code; not heard)
- [ ] Speaker sound: built, but no one is recorded as having heard it. The developer needs to listen. This does not
  block the merge, as I know of no fault in the code
- [x] One logic step a tick, whatever the drawing rate (question 194)
- [x] The random seed, on both machines
- [x] A counted number of rebuild slices each tick (question 189)
- [x] The Apple II known result in the harness, on a IIe and a II+ (these commits do not change it)
- [x] The AppleWin screenshot check
- [x] The same levels and route tables on the C64, the Atari and the Apple II (the NES comes with its batch)
- [x] The example builds for the Apple II with no warning (the suite's build test), and the README gives the build
  and run steps
- [x] Gaps 6-9 are recorded; a spec session still has to sort them
- [x] The skill's Apple II page, with the new points on the keys

The status asks the developer to try the space bar on a real keyboard, with an arrow held and after Down. That would
also show how a real keyboard's repeats compare with the 10 reads. It does not block the merge.
