# Review: V1 batch 4, smashy smashy on the Apple II, the review fixes

Branch `v1-smashy-apple2` at `ac603c9`, against `main` at `6de0157`: the fixes for findings 1 and 2 of
`v1-batch-4-apple2.md`. The commit changes the Apple II's `video`, `input` and `attract`, the test harness and tests,
the README, `gaps.md` and the status. There is no compiler or library change. Suggestions 3-6 and step 6, the
skill's page, have not been started (the new tests cover part of suggestion 3), as the status says. Roadmap V1
(Apple II); decisions 2026-11-22 and 2026-11-29 (question 195).

## Verdict

Verdict: not ready

Both earlier must-fix items are fixed, and I found no error in the new game code. There are two must-fix items:

- The AppleWin check is unreliable: it failed in 3 of my 6 runs of one binary (finding 1).
- The skill's Apple II page, the batch's last step, is not written yet (finding 2).

What I ran:

- **`dotnet test`** (the coding worktree): 11,900 passed and 5 skipped, plus 50 CPU tests, as the status says.
- **`ValidationTests` without the C64 tests**, with `TERN_TARGET` atari, apple2 and nes: 29 passed and 2 skipped
  each. I did not run the whole suite on those targets.
- **The README's three build commands:** 21,006, 22,095 and 22,214 bytes, and 1,987 for `attract.bin`, as it says.
- **The AppleWin check** (`TERN_REAL=1`): 3 failures, then 3 passes (finding 1). I did not run the other
  `TERN_REAL` checks.
- **Scratch tests in a temporary worktree** (not committed, worktree removed): 18 set-ups of 6,000 frames, all with
  the joystick, 12 on a II+ and 6 on a IIe. The stick script was the suite's (from another starting point), a
  changing pseudo-random one, a centred stick, or one held down and right. Three set-ups used the pseudo-random
  script and also pressed Esc to pause, and every 500 ticks set the treasures left to 1. A separate test tried 60
  press times for the seed on each of four set-ups: a IIe and a II+, each with and without a joystick.
- **AppleWin, side by side:** a control program without the game's code, `beb91dc`'s build and this one, in turn, 3
  runs each on a IIe. I did not look at play, use the controls by hand or listen to the sound.

## Findings

### 1. Must fix: the AppleWin check is unreliable

`tests/Tern.Compiler.Tests/Programs/ValidationTests.Apple2.cs`, `Smashy_smashy_shows_its_scoring_page_in_applewin`;
`tests/tools/applewin-shot.ps1`.

This was suggestion 6 of the first review, when the check had passed in all 7 runs. Now it has failed. The batch 3
review made an unreliable Altirra check a must-fix, and "done when" needs this check to pass on the emulator.

| When (2026-11-29) | Run | Result |
|---|---|---|
| 19:22 to 19:24 | the check, 3 runs | 3 failed. I looked at the third: 25.59% of the pixels differed at best, and the title was on show at 28 s and at 37 s (I did not look at the two shots between) |
| 22:27 to 22:34 | 3 side-by-side runs of each build | both builds gave the same page at 16 and 22 s in every run; all 12 of this build's shots from 28 to 37 s matched SCORING, and 11 of the old build's 12 |
| 22:34 to 22:37 | the check, 3 runs | 3 passed |

- **The binary was the same each time.** The three failed runs' `.system` files are byte for byte the one in the
  side-by-side runs (MD5 `a7a826bb...`). The third failed run's `attract.bin` is also the same.
- **I found no sign that this commit caused it.** In the side-by-side runs, the two builds matched at the sampled
  times, apart from the bad capture below and the title's moving colours.
- **I did not find the cause.** A slow AppleWin, as the first review's control program showed, would explain the
  title at 37 s. But the control program and the old build did not run while the check was failing, so this is not
  proven. Other builds and tests of mine may have been running during some of the failures, and desktop programs were
  open. I tested neither as a cause.
- **A capture can also be bad.** The old build's one shot that did not match (run 1, 34 s) was black, with no
  toolbar, though the shots before and after it matched. Taking several shots covers a single bad one, but not a
  slow run.

Fix: wait for the page, not a fixed time. Take shots until one matches or a longer limit passes. SCORING lasts about
12 s, so a shot every 3 s or so would not miss it. `RunScript` stops a script after 2 minutes, so the limit must be
less, or that must change too. At the 12% of real speed the first review saw, SCORING would start only after about
3 minutes. The check should therefore either allow that long or measure AppleWin's speed and report that it is slow.
A slow emulator must not count as a pass. Ignore bad captures too. Record these results in the status and `gaps.md`.
Run the fixed check several times. If AppleWin's slow state can be reproduced, run the check in it too; if not, say
so.

### 2. Must fix: the skill's Apple II page (step 6) is not written

Roadmap V1 (Atari item): "The Apple II and the NES get theirs with their batches." The status leaves step 6 until
after this review, so this is the batch's remaining work, not a fault in the commit. It is a must-fix so that the
branch is not merged as finished without it. The page should be as full as `atari.md`, with examples that
`SkillTests` checks and measured costs. It should use the numbers from after the fixes.

### 3. Suggestion: a gap between polls is now over the limit

`examples/smashy-smashy/src/nav.tern`, `decide()`; `apple2/video.tern:571`. This is the first review's finding 4,
still open, with a new measurement.

**One gap in play on a IIe was 4,580 cycles, over the 4,550 limit.** It came in a level 5 set-up, with the joystick,
at the 1,343rd tick of play in a run that also paused. The gap itself was in normal play: `nav.decide()` ran
`carry_decide`, `find_hideout` (with its `mem.fill`), `next_link` and `take_link` before the next poll. The other
five IIe set-ups had at most 4,191.

A gap just over the limit loses a tick only when it covers the whole blank, which for this one is a window of about
30 cycles in a frame of 17,030. So the effect is small, and I did not check whether this one lost a tick. But the
comment ("the longest time between two measured in play is 4,299 cycles") is wrong, and the status's 4,177 is only
the scripted game's.

A poll after `find_hideout` in `nav.decide()` would split this gap. The first review's other advice still applies:
add a poll after `input.read()`, play a later level in the sprite test, and correct the numbers. Check that the C64
and Atari builds stay byte for byte the same.

### 4. Suggestion: the II+'s speed range is wider than the status says

`docs/status.md` (question 194 and the fixes' entry); `gaps.md`, "Apple II review fixes".

They give 50.2 to 50.6 ticks a second over 6,000 frames. That is for one script from one starting point. My runs on
a II+ with the joystick, without pauses:

| Stick script | Ticks a second |
|---|---|
| The suite's, from another starting point (levels 1, 5, 9) | 51.7, 51.0, 51.6 |
| Pseudo-random (levels 1, 5, 9, 14) | 50.5, 50.0, 49.5, 49.5 |
| Held down and right (level 9) | 50.8 |
| Centred, so the player does not walk (levels 1, 9) | 52.4, 52.6 |

So the range is 49.5 to 52.6, at most about 5% from 50 and well inside the 10% the other II+ test allows. This is
not a fault, and the estimates need no change. I left out the two runs with pauses (both 49.3), because the count
stops at each pause, which may affect the average: the IIe run with pauses, which counts real frames, also gave 49.3,
against 49.8 to 50.1 without pauses. Give the wider range in question 194, since the developer will decide from it.

### 5. Suggestion: test the joystick's limits

`apple2/input.tern`, `read_stick()`. This is what is left of the first review's finding 3. The known result on a II+
now covers a centred stick and left, right and down at their end values. Still to test: values on both sides of the
two limits (about 64 and 192), and one axis timing out before the other at other values. The joystick has not been
tried in AppleWin either.

### 6. Suggestion: the "noise" effect repeats the same clicks on every tick

`apple2/sound.tern`, `noise()`. This is the first review's finding 5, unchanged. I did not hear it this time either.

## Earlier must-fix items

Both are fixed:

- **1, the II+'s speed with a joystick: fixed.** The harness's joystick uses 11 cycles a count, as the first
  review's did. Both causes the commit names are in the old code: `read_stick()` was not counted, and the 70 units
  carried were less than a drawing of 6 objects (90). Play now runs at 49.5 to 52.6 ticks a second (finding 4),
  where it was about 44. At least a third of the ticks are drawn in every set-up.
- **1, `spent` overflowing: checked.** By my reading, 250 is the most in play (90 carried, 15 for slices, 5 for the
  joystick, 28 for logic and 112 for 8 objects). I also read the pause, level complete, the game over and READY?,
  where `video.message()` can draw before `wait_frame()` does, and found no path past 255. `idle()` sets it back
  to 0. In my II+ runs, which included pauses, game overs and 2 completed levels, it reached 193 and never wrapped.
  A IIe does not use `spent`, so its wrapping there does no harm.
- **2, the random seed: fixed.** Both waits count until a button or a key goes down. By my reading, a key's strobe
  stays set until `read()` clears it, so a short key press in the wait also stops the count; I did not test that
  with a key. In my test, button presses at different times in a wait gave different seeds in the results I looked
  at on all four set-ups. Presses during a tick's work shared one, as the new comment and the status say. That, and
  overlaps between neighbouring reads, is why the 60 press times (12 around each of 5 reads) gave 23 to 30
  different states. The new test reads the state before any test sets it, and includes presses 256 reads apart.

## Also checked

- **The unit:** by calculation, `WAIT` takes 281 cycles for 8; the rest of the 321 is the call, the loop and the new
  test of the buttons and the keyboard. I did not measure the pass. The title and pages pass their 10% timing test on
  all three of its set-ups.
- **The new tests:** the speed test's 4% limit would not allow the old 44 ticks a second (I did not run it on the old
  build), and the known result is one file for the IIe's keys and the II+'s joystick.
- **Simplicity:** `input.waited` replaces `video.spins`, and one `count_wait()` serves both waits. I found nothing
  to remove.

## Provisional choices

Questions 194, 196, 197 and 198 are still not blocking, and none is costly to undo. The fixes change 194's numbers
and constants, and how much time is carried, all in the Apple II's front end. Finding 4 gives it a wider range.

## Done when

The roadmap's Apple II items and the parts of V1's "done when" that apply to this batch. The first review has the
details for the items this commit does not change.

- [x] What fits was measured first, and nav's tables did not need slimming
- [x] Software sprites, shifted through tables, in plain Tern and measured against assembly
- [x] The lo-res title, and the title and pages as an overlay (loading: question 197)
- [x] The actors jitter and the speaker thumps in place of the shake (in the code; not heard)
- [ ] Speaker sound: built but not heard (finding 6)
- [x] One logic step a tick, whatever the drawing rate, now also on a II+ with a joystick (an estimate, question 194;
  see finding 3 for the IIe)
- [x] The random seed, on both machines
- [x] A counted number of rebuild slices each tick (question 189)
- [x] The Apple II known result in the harness, on a IIe and a II+
- [ ] The AppleWin screenshot check: unreliable (finding 1)
- [x] The same levels and route tables on the C64, the Atari and the Apple II (the NES comes with its batch)
- [x] The example builds for the Apple II with no warning, and the README gives the build and run steps
- [x] Gaps 6-9 are recorded; a spec session still has to sort them
- [ ] The skill's Apple II page (finding 2)
