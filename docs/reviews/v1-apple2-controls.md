# Review: V1, Apple II controls and 50 Hz

Branch `v1-apple2-controls` at `355f1da` (four commits from `main` at `a249add`). This is the branch's first review.
`main` has one later commit, the Atari treasure colours test, which changes only `docs/decisions.md` and
`docs/roadmap.md`. The branch does not change those files.

## Verdict

Verdict: ready

There are no must-fix items and one suggestion, about comments. The milestone's work is done and matches the
decisions. A few checks with a real keyboard or real machines were not done. They are listed at the end.

What I ran, in the coding worktree except where noted:

- **`dotnet test`:** 12,034 compiler tests passed and 6 were skipped. My output left out the CPU tests' result, so
  I ran that project again by itself: 50 passed.
- **`ValidationTests` and `SkillTests` without the C64 tests**, with `TERN_TARGET` apple2, atari and nes: 72 passed
  and 3 skipped on each. The whole suite was not run on those targets.
- **The builds:** I built smashy smashy from `main`'s source and from the branch's, both with the branch's compiler
  (the branch changes no compiler or library code). The `.prg` and `.xex` files are byte for byte the same. The
  Apple II build is 22,263 bytes (22,346 on `main`) and the overlay 2,038. 8 bytes are free at the end of `$1FFF`
  and 363 after the variables, as the status says.
- **AppleWin:**
  - The suite's SCORING check (`TERN_REAL=1`) passed.
  - I booted the branch's build on an enhanced IIe with `-50hz` and on a II+ with a language card, with no input. On
    the II+, PRESS FIRE OR OPEN APPLE fits and blinks. On the IIe, all of HOW TO PLAY's text fits, and its sprites
    are beside their lines. I did not look at the prompt's text on the IIe or at HOW TO PLAY on the II+.
  - AppleWin's manual says that it hooks Alt+Esc by default, and that `-no-hook-system-key` turns this off, as the
    README says.
- **Two changes undone together** in a temporary worktree (since removed): the IIgs check, and `count_wait()`
  ignoring keys. I ran only the tests of 50 Hz detection, ticks and the seed. Four cases failed: one of detection and
  one of the ticks, both for a 50 Hz IIgs, and the seed with a key first on a IIe and on a II+. The other 13 passed.
  The status's other two such checks (one fire button, and the skip at 50 Hz) were not repeated.
- **Gap 7's one-byte loop with its index read through a pointer:** my own version gave 833 and 808 cycles, as in
  `gaps.md`. `SkillTests` checks the `costs.md` examples, which cover two more of the table's five rows. The other
  two (an index made of two array bytes) were not measured again.

## Findings

1. **suggestion: comments still call settled choices provisional.**
   `examples/smashy-smashy/src/apple2/video.tern:564` says "the ticks (provisional, question 194)". Question 194 was
   settled on 2026-11-30, and this milestone builds its 50 Hz part in the code below that line. `input.tern:1` says
   "(V1 batch 4, step 1; provisional)", but the same day's decision settled the controls. `title.tern:4`, which the
   branch does not change, says "(provisional, question 197)", and that is settled too. Someone reading the example
   would think that these choices are still open. Remove "provisional" from all three, and name the decision where
   it helps. `video.tern:570` is also 121 characters long, so it can be wrapped in the same edit. Only comments
   change, so the program files should stay the same.

## What I checked

- **Fire:** `input.read()` takes fire only from the two buttons. `KEY_SPACE`, `key_dir`, `OTHER`, `key_age`,
  `NEW_PRESS` and `draw_level()`'s reset are gone from the source. The arrows, Down and Esc work as before.
- **`count_wait()`:** it now stops only for the buttons, the only inputs that count as fire, so a key pressed
  earlier in the same wait no longer hides when fire was pressed.
- **The 50 Hz check:** it waits for the picture and then for the start of a blank, so it does not matter where in
  the frame the game starts. `apple2.wait(84)` is 18,787 cycles. At 60 Hz that is 1,757 cycles into the next blank
  (4,550 long). At 50 Hz it is 1,493 cycles before the next blank. The wait loop's few cycles of error are small
  next to both. In the listing, `sec` comes just before `jsr $FE1F` and `bcc` just after it. The code after the call
  does not use any register value from before it, so it does not matter that the ROM routine changes registers. A
  II+ and a IIc skip the call, since `has_vbl` is false there.
- **`poll()`:** only the sixth-frame skip depends on `hz50`. A IIgs never sets `hz50`, as decided.
- **The test harness:** in `Apple2Chips`, frame length, CPU speed and the IIgs's reversed blank bit are separate
  settings, and the defaults give the same 60 Hz machine as before. The expected-result files did not change.
- **Skill:** `pace.tern` has the same 50 Hz check as the game, and `controls.tern` and `seed.tern` use only the
  buttons for fire. The text says which results come from AppleWin and which from a simulated IIgs. A search of the
  skill, the guide and the game's README found no text that still offers the space bar as fire.
- **Question 204** (should guide 11.13 also show a loop where the helper is slower?) does not block. It is only
  about the guide's text, and `costs.md` already shows one faster case and one slower case. The status marks no
  other choice as provisional.
- **Methods over 100 lines:** none in the new C# tests and harness code. No compiler code changed.

## Done when

- [x] **Fire is the buttons only, with its tests:** either Apple key with each arrow, with either pressed first
  (and with Esc); a short jump when the key is let go early; the space bar does nothing (in play, on a II+ and on
  the title); and the seed depends on when fire is pressed, also with a key pressed first.
- [x] **The 50 Hz change is built, with its tests:** which machines count as 50 Hz (nine cases), and the ticks in
  300 frames: 250 on a 60 Hz IIe, 300 at 50 Hz, and 250 on a IIgs at either rate. It adds 32 bytes by the status's
  figure. I measured only the final size.
- [x] **The known results pass,** at 60 Hz with no change to the files, and on the IIe at 50 Hz too.
- [x] **The AppleWin checks are done,** as far as window messages allow. `gaps.md` records Alt with each arrow and
  with Esc, and `-50hz` and `-60hz`. I did not repeat the key checks or read `hz50` in AppleWin. The README covers
  Alt+Esc, from AppleWin's manual.
- [x] **The help page, the README and the skill match.** The README has the new measured speeds, says that the IIgs
  and the IIc are not tested, and gives 41.7 for a 50 Hz IIgs. I did not repeat the 100 speed runs.
- [x] **Gaps 6 and 7** are in `costs.md` (sections 11 and 12) and marked sorted in `gaps.md`, where gap 6 has the
  local-halves form. `draw_lines` did not change.

## For the developer

The status lists these as not done, and this review did not do them either: Alt+Esc and play on a real keyboard,
the joystick in AppleWin, the sound, and any real machine. A 50 Hz II+ was not run. The IIgs was only simulated, and
an accelerated IIe could be taken for 50 Hz. None of this needs to hold up the merge.
