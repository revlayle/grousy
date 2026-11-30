# Review: V1 batch 4, smashy smashy on the Apple II, the poll in `pick()` and the space bar

Branch `v1-smashy-apple2` at `aec795f`, against `main` at `fbf6593`: the three commits after the merge `b5ba64b`.
They add the poll that `v1-batch-4-apple2-followup3.md` suggested, and fix a problem the developer found: on a IIe's
keys, the space bar pressed with an arrow held made the player jump straight up. They change the game, its tests,
`Apple2Chips`, the skill's `apple2.md`, `gaps.md`, the `README` and the status. No compiler or library code changed.
Roadmap V1 (Apple II); decisions 2026-11-22 and 2026-11-29 (question 195).

## Verdict

Verdict: ready

There are no must-fix items. The poll is done. The space bar's fix works for the case the developer found, and its
tests catch each part of it that I undid. There are two suggestions: some key sequences still leave the space bar
dead, and the README gives an old size.

What I ran:

- **`dotnet test`** (the coding worktree): 11,919 compiler tests passed and 6 skipped. The 50 CPU tests passed in a
  separate run.
- **`ValidationTests` and `SkillTests` without the C64 tests**, with `TERN_TARGET` atari, apple2 and nes: 55 passed
  and 3 skipped on each. I did not run the whole suite on those targets.
- **With `TERN_REAL=1`:** the AppleWin check (one run, matched at 30 s, 0.00% different). I did not run the VICE and
  Altirra checks, or the `RunScript` test.
- **Builds before and after** (`b5ba64b` and `aec795f`): the C64's and the Atari's programs are byte for byte the
  same. The Apple II's went from 22,247 to 22,340 bytes, with 46 bytes free at the end of `$1FFF` and 103 after the
  variables, as `gaps.md` says. The overlay grew too (finding 2).
- **Scratch harness runs:** key sequences, the gaps between polls, each change undone, and a try at a fix for
  finding 1. None was committed, and their worktrees are removed.

I did not play the game in AppleWin or on a real keyboard, repeat the key probe, or listen to any sound.

## Findings

### 1. Suggestion: after Down or Esc with an arrow still held, only the first press of the space bar counts

`examples/smashy-smashy/src/apple2/input.tern`, `read()` (`if dir != 0 && ...`); `gaps.md`, "While an arrow is kept"
and "What is left"; `apple2.md` section 8; `docs/status.md`, "What is left".

A later press counts only while `key_dir` holds left or right. Down, Esc and any other key clear it, but the arrow
may still be down. The keyboard then goes on saying that a key is down when the space bar is let go, so each later
press looks like the first one still held. I ran the game's own `input.read()` with the test's `ReadKeys`, on a IIe:

| Keys, with right down all the time | Reads that start a press of fire | Expected |
|---|---|---|
| Right, down tapped, then space pressed at reads 4, 19 and 35 | 4 only | 4, 19, 35 |
| Right, Esc, then space pressed at reads 4 and 19 | 4 only | 4, 19 |

The first could well happen in play: run right, tap down to fast-fall, then jump. From these reads, the first jump
goes straight up, and then the space bar does nothing until no key is down or another key is pressed. Holding down
itself while pressing the space bar gives the keyboard the same state. The old code had no way to see these presses
either, and an Apple key as fire avoids the problem, so it does not block the merge. But it is the same kind of
problem as the one fixed, and no "What is left" list has it. `gaps.md` says that with no arrow kept, "the bit for a
key down shows when the space bar is let go". That is true only when no other key is down.

I tried a fix: a marker in `key_dir` for any other key.

- Add `const OTHER: u8 = $80`, which is not a control's bit.
- Set `dir = OTHER` for down (as well as `joy |= DOWN`), for Esc (as well as `joy |= STOP`), and in the `_` case.
- Change `joy |= dir` to `joy |= dir & (LEFT | RIGHT)`.

Both sequences then gave every press. Down is still not kept as a direction. The program grows by 17 bytes, to
22,357, which the padding takes: the 46 and 103 bytes stay free, and the overlay's size does not change. I ran 31
tests with it, and all passed: my scratch one, which only prints, and the tests named for smashy smashy on the
Apple II, except those of the II+'s speed and of the seeds. I did not run the rest of the suite or the AppleWin
check with it. It needs tests for the two sequences. As with an arrow, the first repeat of a held space bar then
counts as a press after one of these keys.

This does not bring back the first jump's direction: the keyboard cannot show whether right is still down.

It also does not cover `draw_level()`, which sets `key_dir` to 0. From the code, if an arrow stays down over READY?
and the space bar is pressed meanwhile, the same thing happens when play starts. I did not run that case. Setting
`OTHER` there might cover it, but a space bar held alone over READY? could then get a press from a repeat.
Either choose that or add the case to "What is left".

If the code stays as it is, add these cases to "What is left" in `gaps.md` and the status, correct the sentence in
`gaps.md`, and say in `apple2.md` that the method does not cover them.

### 2. Suggestion: the README gives the overlay's old size

`examples/smashy-smashy/README.md`, line 22: "`attract.bin` (1,987 bytes ...)". It is now 2,053 bytes (`$4000` to
`$4804`), 66 more, and still well inside its 7,168. `attract.tern` did not change. The old and new symbols show that
the zero page is shared out differently: several of the overlay's variables, such as `attract.put_tile.row` and
`attract.put_digit.d`, are no longer in it. The two new variables in `input.tern` are the likely reason, but I did
not test that.

Correct the README. In `gaps.md`, add the overlay's 66 bytes to the build's numbers for this round: its 93 bytes are
only the `.system` file's. The 1,987 in the status' step 3 was right for that step.

## The earlier suggestion

**The poll in `pick()`: done.** It is the first line of the loop, as suggested. The comment in `video.tern`,
`gaps.md` and question 194 have the new number. I measured it again with new pseudo-random scripts: a IIe, 6,000
frames each, levels 1, 9 and 20, three scripts each for the keys and for the joystick. The scripts for the keys mix
the space bar and button 0 as fire. The timer was kept from running out.

| IIe | Runs | Ticks a second | Longest gap between polls |
|---|---|---|---|
| Keys | 9 | 50.00 to 50.07 | 3,525 |
| Joystick | 9 | 49.72 to 49.95 | 3,525 |

The longest gap is the recorded 3,525, and the speeds agree with the recorded ones. No run had an index error. I
did not run the scripts of the third follow-up review (its 3,836 and 3,703), which are not recorded. I did not
measure the II+ again: `poll()` returns at once there, and the suite's tests of its speed pass.

There were no open must-fix items. Those of the first two reviews were already fixed. These commits do not undo
them: the tests for the II+'s speed, the random seed, the AppleWin page and the skill still pass.

## The space bar's fix

- **What is kept:** left or right, only while the space bar follows it directly. Each read works out `key_dir`
  again, so it is forgotten when a read finds no key down or another key. `draw_level()` forgets it before play.
- **New presses:** `key_age` stops at 10, so it cannot wrap around. Every press or repeat that a read takes sets it
  to 0. In my runs, repeats of the right arrow just before the space bar did not hide its first press, and a repeat
  of the space bar after a longer wait counted as a press, as `gaps.md` says.
- **On a II+:** a key counts only in the read that takes it, so no arrow stays kept while nothing is pressed. The
  test covers this.
- **`Apple2Chips`:** the change adds a way to press the same key again (bit 7). It matches the probe's table: a key
  let go while another stays down changes nothing.

The 10 reads come from one set of repeats sent about every 50 ms in AppleWin. Slower repeats (a Windows setting)
could be 10 reads or more apart, and each would then count as a press. I did not try that or a real IIe. The status
asks the developer to try the space bar with an arrow held. With a real keyboard, that would also show how its
repeats behave.

## Do the tests catch what they are for?

Each change was made alone, with the same 31 tests as in finding 1:

| Change | Failed |
|---|---|
| The arrow not kept | 4 tests, among them the steps, the presses 40 reads apart and the two jumps |
| No new press | the presses 10 and 40 reads apart, the two jumps |
| No wait between presses | the presses 3 and 9 reads apart |
| No check for a kept arrow | the presses 10 and 40 reads apart |
| 11 reads, not 10 | the presses 10 reads apart |
| 9 reads, not 10 | the presses 9 reads apart |
| `draw_level()` does not forget the arrow | the READY? test |
| The poll in `pick()` removed | none |

No other test failed in the last seven runs. The output I kept of the first run starts partway through its list, so
I name only three of its four failures. None of these tests covers the poll in `pick()`: the scripted games stay
under their limit of 4,000 without it. The branch does not say that a test covers it, and a long gap there needs
several slow tries in a row, so the measurements above are enough.

## Provisional choices

Questions 194, 196, 197 and 198 are still not blocking, and none is costly to undo. These commits add numbers to
question 194. The controls were already listed as provisional. I count the kept arrow and `NEW_PRESS` with them:
they are only in the Apple II's `input.tern`, apart from one line in its `video.tern`, so they are easy to change.

## Done when

The roadmap's Apple II items and the parts of V1's "done when" that apply to this batch. The earlier reviews have the
details for the items these commits do not change.

- [x] What fits was measured first, and nav's tables did not need slimming (the build still fits)
- [x] Software sprites, shifted through tables, in plain Tern and measured against assembly
- [x] The lo-res title, and the title and pages as an overlay (2,053 bytes now, finding 2; loading: question 197)
- [x] The actors jitter and the speaker thumps in place of the shake (in the code; not heard)
- [ ] Speaker sound: built, but no one is recorded as having heard it. The developer needs to listen. This does not
  block the merge, as I know of no fault in the code
- [x] One logic step a tick, whatever the drawing rate (question 194; the gaps and speeds above)
- [x] The random seed, on both machines
- [x] A counted number of rebuild slices each tick (question 189)
- [x] The Apple II known result in the harness, on a IIe and a II+ (these commits do not change it)
- [x] The AppleWin screenshot check
- [x] The same levels and route tables on the C64, the Atari and the Apple II (the NES comes with its batch)
- [x] The example builds for the Apple II with no warning, and the README gives the build and run steps (the
  overlay's size is old, finding 2)
- [x] Gaps 6-9 are recorded; a spec session still has to sort them
- [x] The skill's Apple II page, with its corrections and the space bar's points (finding 1 adds to them)
