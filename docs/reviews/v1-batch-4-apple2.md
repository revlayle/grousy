# Review: V1 batch 4, smashy smashy on the Apple II, steps 1-5

Branch `v1-smashy-apple2` at `beb91dc`, against `main` at `8984cd2`. Roadmap V1 (smashy smashy, Apple II);
decisions 2026-11-22 (questions 188-189) and 2026-11-29 (question 195). The branch changes the example, the test
harness and its tests, `applewin-shot.ps1` and the status. There is no compiler or library change, so the
benchmarks and `SkillTests` do not move. Step 6, the skill's Apple II page, comes after this review.

## Verdict

Verdict: not ready

There are two must-fix items, both on the II+, one of the two machines the checks name. With the joystick it needs,
play runs at about 44 ticks a second, not the 47 to 50 the status gives (finding 1). It can also start only 256
different games (finding 2). Both fixes should be small and need no spec decision. I found no error in the sprite
drawing, page flipping, overlay loading or tile updates.

What I ran:

- **`dotnet test`** (the coding worktree): 11,893 passed and 5 skipped, plus 50 CPU tests, as the status says.
- **`ValidationTests` without the C64 tests**, with `TERN_TARGET` atari, apple2 and nes: 22 passed and 2 skipped
  each. I did not run the whole suite on those targets.
- **The AppleWin SCORING check** (`TERN_REAL=1`): passed in all 7 runs. I did not run the other `TERN_REAL` checks.
- **The README's three build commands:** 21,006, 22,095 and 22,169 bytes, and 1,987 for `attract.bin`, as it says.
- **A scratch harness test** (not committed): 9 set-ups of 6,000 frames each, on a IIe and a II+, over levels 1, 5
  and 9. It added a joystick to `Apple2Chips`: an access to `$C070` starts each paddle timer, at 11 cycles a count,
  and the play script moves the stick (0, 128 or 255). It compared both pages' background every third tick of play
  and found no wrong byte. There were no index errors.
- **AppleWin, a scratch build that starts a game by itself:** the title and READY? on a IIe and a II+, and play on
  the IIe. I did not see play on the II+. I did not listen to the sound or use the controls by hand.

## Findings

### 1. Must fix: on a II+ with a joystick, play runs at about 44 ticks a second

`examples/smashy-smashy/src/apple2/video.tern:593` (`LOGIC`) and `wait_frame()`; `input.tern`, `read_stick()`.

A II+'s keyboard does not show a held key, so "the II+ needs the joystick" (`input.tern:8`). `Apple2Chips` has no
joystick: its paddle timers never time out, so `has_stick` is false and `read_stick()` never runs in play. In the
tests a II+ player can hardly move either, because an arrow key counts only for the tick it is pressed. The
harness's II+ speeds therefore leave out the stick's cost and most of the player's movement.

Measured on a II+ with the scratch test's joystick (6,000 frames):

| | Cycles a tick | Ticks a second |
|---|---|---|
| No joystick, level 1 (the player hardly moves) | 20,021 | 51.1 |
| Joystick, level 1 | 23,100 | 44.3 |
| Joystick, level 9 | 23,173 | 44.1 |

20,436 cycles a tick is exactly 50. With the joystick, a tick takes about 13% longer than that, and the game and
its timer slow down with it. That misses the "within 10%" that
`Smashy_smashy_starts_a_game_on_the_apple2(iie: false)` allows, but that test plays without a joystick. At 44.3
ticks a second, its 300 frames would have about 221 ticks, and it requires at least 225. The joystick runs take
3,079 to 3,152 cycles more than the run without one. `read_stick()`'s loop accounts for at most 2,108 of that
(62 passes of 34 cycles). I did not measure what makes up the rest. The player moves in those runs, so more logic
and drawing is likely.

Question 194 accepts that a II+'s speed is an estimate. This is different: the estimate was set from runs without
the only control a II+ has.

Fix: add a joystick to `Apple2Chips`, measure a scripted II+ game with it, and set the estimate from that. The
stick's cost may need units of its own, counted only when `has_stick` is set, since the title and the pages read
it too (`TITLE_LOGIC` is 27, `PAGE_LOGIC` is 2). Check that `spent`, a `u8`, still cannot overflow. By my
reading it can reach 240 now: 70 carried over, 18 for slices, 32 for logic and 120 for 8 objects. **Only 15 more
units fit.** Add a test of a II+ game played with the joystick that checks its ticks a second, and correct the
numbers in the status, question 194 and `gaps.md`.

### 2. Must fix: a II+ has only 256 different games

`examples/smashy-smashy/src/apple2/input.tern:116`, `seed_random()`; `video.tern:685`.

The seed is `seed`, a `u8` that counts input reads, and `video.spins`. `spins` goes up only in `wait_frame()`'s
`has_vbl` branch. On a II+ and a IIc it stays 0, so `rnd_b` and `rnd_c` are always 0 and `rnd_x` always equals
`rnd_a`. That leaves 256 possible states.

The state at `game.new_game`, for the three games of one run of the scratch test on each machine, before the test
set its own seed:

| | x / a / b / c |
|---|---|
| IIe | 167/16/183/21, 24/133/157/187, 214/188/106/165 |
| II+ | 18/18/0/0, 72/72/0/0, 139/139/0/0 |

The comment says the seed depends "on when fire was pressed within a tick". On these machines it depends only on
the number of reads, modulo 256. The status does not list this. The tests miss it because `SeedSmashy` replaces
the state at `new_game`.

Fix: get more variation on machines without the vertical blank bit. For example, sample the button in `pass()`
between its units of about 290 cycles, and count the units until the press. A 16-bit read count is simpler, but
the seed would still not depend on when in a tick fire was pressed. Any time this adds to a unit belongs in
finding 1's measurement. Add a II+ test that reads the state **before** `SeedSmashy` changes it. It should show
that presses at different times, including reads 256 apart, give different states. Correct the comment.

### 3. Suggestion: test the joystick's directions

`examples/smashy-smashy/src/apple2/input.tern:59`; `tests/Tern.Compiler.Tests/Harness/Apple2Chips.cs:134`.

The tests cover only the no-joystick case, so nothing checks that a centred stick is detected or that left, right
and down are read correctly. The status says the joystick has not been tried in AppleWin either. From the listing,
a pass does take 34 cycles, as `STICK_LOOP` says. With finding 1's joystick in the harness, test a centred stick,
each direction, values on both sides of the two limits (about 64 and 192), and one axis timing out before the
other.

### 4. Suggestion: the longest time between polls is nearer the limit on level 9

`examples/smashy-smashy/src/enemies.tern:265`; `video.tern:570`.

The limit is 4,550 cycles. The sprite test plays only level 1, where the longest gap is 4,177. **On level 9, the
scratch test measured 4,390 on a IIe**, with and without the joystick, so 160 cycles are left. `video.tern` gives
4,299 as the longest measured in play. No gap in the scratch test's IIe play went over the limit. The level 9 gap
is in `nav.decide()`: it ran `carry_decide`, `find_hideout` and `go_to` before the next poll. In one joystick run
(level 5, 4,221 cycles) the longest gap instead ran from `input.read()` to the first poll in `enemies.update()`.

A `video.poll()` inside `nav.decide()`, such as after `find_hideout`, would split the first gap, and one after
`input.read()` in `play()` would split the second. `poll()` is an empty `inline fn` on the C64 and the Atari;
check that their builds stay byte for byte the same. Have the sprite test play a later level as well, and update
the comment and the numbers.

### 5. Suggestion: the "noise" effect repeats the same clicks on every tick

`examples/smashy-smashy/src/apple2/sound.tern:100`, `noise()`.

`noise(count)` reads the ROM at `$F900 + count` down to `$F901`, starting again on each call. By my calculation
from the tables, `DAMAGE` makes 4 clicks on each of its 8 ticks. Each burst that plays as noise therefore uses
the same four delays, which may sound like a buzz. The thump replaces some of the bursts. I worked this out from
the code and did not hear it.

Moving the place it reads from on each tick, for example by `at`, would vary the delays. Listen to it before and
after the change.

### 6. Suggestion: record that AppleWin's speed can drop, and make its check allow for it

`docs/status.md` (AppleWin); `gaps.md` (steps 4 and 5);
`tests/Tern.Compiler.Tests/Programs/ValidationTests.Apple2.cs:396`.

The status says that the first SCORING screenshot showed the title at 31 s, and that the cause was not found. I
saw something similar: in one of five IIe runs, the scratch build's 5-second title was still up at 25 s.

To leave the game out of it, I ran a small control program in AppleWin. It fills one cell of the text screen for
each 0.24 s of CPU delay. In the steady stretches, it filled 13 or 14 cells in 4 s of clock time, about 80-85% of
real speed, which fits the status's 82%. In other stretches it filled about 2, or 12%, and some runs changed speed
partway. **So AppleWin can slow down this much without the game's code.** That could explain the 31 s screenshot,
but does not prove it.

I do not know what causes the slowdown, and these runs do not give a failure rate:

- **The desktop may have been in use.** One capture was of a window's system menu (Restore, Move, Minimize, Close),
  not AppleWin's screen. A capture at 24 s in another run was black, with part of the toolbar missing.
- **Keeping the window on top is not a proven fix.** I tried it in four runs with a scratch copy of the script. At
  least one still slowed down. Another was slightly slower by 20 s, and its 24 s capture was the menu.

The check passed in all 7 of my runs, so this is a suggestion. At 12% speed, though, SCORING would not show by the
last shot at 37 s. Record the control result in the status and `gaps.md`. The check could keep taking shots until
one matches or a longer time limit passes, or the script could report when AppleWin runs slowly. The script could
also reject a capture that is not the size of AppleWin's screen.

The status's other open AppleWin note, the fast-fall target showing with no input, **is not a bug**.
`player.update_target()` shows the target when the player is in the air (but not floating) above a solid or
damaged tile, with or without input. The note can be closed.

## Checked and found right

I checked these by reading the code, and also by running it where noted.

- **Sprite bytes:** `(d | opaque[b]) ^ flip[b]` leaves the object's pixels on and their neighbours in the byte off.
  It sets the palette bit, and a byte with no pixels does not change. `draw_lines` in the listing is the code
  `gaps.md` describes. I did not repeat its `tern bench` comparison with assembly (2,326 cycles against 2,254,
  3.2%, within the 5% rule).
- **Sprite positions:** x just left of the screen, at each shift, and at the right edge (302: columns 37 to 39)
  stays inside the line. y at the bottom, with the shake added, stays on the map, and so do erases that cross into
  the next tile row. `move_up()` stops at y 0, so a jump does not wrap y round to the bottom.
- **The two pages:** tile changes go to the page not on show, then to the other one after `show()`. When the list
  of 16 is full, they are drawn on both at once. The target is cleared or still on a solid, damaged or floor tile
  wherever tiles are drawn, so `cell_gfx()` does not read outside `target_gfx`.
- **The overlay:** nothing in it draws on page 2. It is marked as not loaded before the game clears that page, and
  that code is resident. The missing-disk message draws on page 2 only when a load has failed. A failed read still
  closes the file.
- **READY?:** it takes about 3.2 s on a IIe and 3.9 s on a II+ in the harness, including generating the level.
- **The known results:** the Apple II one sets the seed, runs its script by ticks and leaves out the picture.
  `nav.slowest_build` counts ticks, not time. `levels.txt` is one file for all three machines: it lists the tiles,
  platforms and links, and has a hash of the route tables.
- **The shared modules:** `game.tern` holds the game's states, which were in `main.tern`. The C64 and Atari
  expected results did not change, and their tests pass.

## Earlier reviews

This is the branch's first review, so there are no earlier must-fix items to check.

## Provisional choices

None of these is costly to undo, so none needs to block:

- **194 (ticks):** this is confined to the Apple II's `video`, `input` and `attract`, apart from the `poll()` and
  `idle()` calls in the shared logic. The question should wait for finding 1's new numbers.
- **196 (a main file for each memory map):** two short main files around `game`.
- **197 (the game's own MLI calls):** it differs from decision 195, which names `load_bin`. The status and
  `gaps.md` say so and give the reason, the 1 KB buffer. It is limited to `title.load()` and its tables.
- **198 (the overlay import's warning):** the workaround is one constant.
- **The art, colours, layout, thump and controls:** all in the front end.

## Done when

The roadmap's Apple II items and the parts of V1's "done when" that apply to this batch:

- [x] What fits was measured first, and nav's tables did not need slimming
- [x] Software sprites in hi-res: masked, stored once, shifted through tables, drawn on the page not on show
- [x] The sprite routine is in plain Tern and was measured against assembly (the coding session's numbers)
- [x] A lo-res title with mixed text; the title and pages are an overlay in page 2's memory (loading: question 197)
- [x] The actors jitter and the speaker thumps in place of the shake (in the code; not heard)
- [ ] Speaker sound: built but not heard (finding 5)
- [ ] One logic step a tick, whatever the drawing rate: 49.7 to 50.1 ticks a second on a IIe in the scratch test,
  but about 44 on a II+ with a joystick (finding 1)
- [ ] The random seed: a II+ has only 256 (finding 2)
- [x] A counted number of rebuild slices each tick (question 189)
- [x] The Apple II known result and an AppleWin screenshot (passed in 7 runs of 7; see finding 6)
- [x] The same levels and route tables on the C64, the Atari and the Apple II (the NES comes with its batch)
- [x] The example builds for the Apple II with no warning, and the README gives the build and run steps
- [x] Gaps 6-9 are recorded; a spec session still has to sort them
- [ ] The skill's Apple II page (step 6, after this review)
