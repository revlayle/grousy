# Review: V1 batch 4, smashy smashy on the Apple II, the AppleWin check and the skill's page

Branch `v1-smashy-apple2` at `327dcb8`, against `main` at `1df9b7b`: the fixes for findings 1 and 2 of
`v1-batch-4-apple2-followup.md`. The commits change the AppleWin check and `applewin-shot.ps1`, add the skill's
`apple2.md` (with links to it in `SKILL.md`), and update `gaps.md` and the status. No game, compiler or library
code changed. Roadmap V1 (Apple II); decisions 2026-11-22 and 2026-11-29 (question 195).

## Verdict

Verdict: ready

Both must-fix items are fixed, and I found no new one. There are nine suggestions. Five are new (findings 1-5), and
four are the follow-up review's findings 3-6, still open (findings 6-9 here).

What I ran:

- **`dotnet test`** (the coding worktree): 11,901 passed and 5 skipped, plus 50 CPU tests, as the status says.
- **`ValidationTests` and `SkillTests` without the C64 tests**, with `TERN_TARGET` atari, apple2 and nes: 37 passed
  and 2 skipped each. I did not run the whole suite on those targets.
- **The AppleWin check** (`TERN_REAL=1`), 4 runs, all passed with 0.00% of the pixels different. Three normal runs
  matched at 30 s. In the fourth, I made Windows ignore AppleWin's timer resolution, the method in `gaps.md`, and it
  matched at 174 s, as `gaps.md` says. AppleWin did not slow down by itself in my runs, and I did not run the case
  where no shot matches. I did not run the other `TERN_REAL` checks.
- **Scratch harness tests of the page's examples** (not committed, temporary worktree removed); results below.
- **AppleWin, examples from the page:** `frame.tern` and `lores.tern` on an enhanced IIe, and `game.tern`'s first
  picture on a II+. I also ran `tile.tern` and `sprite.tern` on the IIe, with a `main` changed to clear and show page
  1. I did not press any keys, use a joystick or listen to the sound.

## Findings

### 1. Suggestion: the page's II+ speeds leave out the fastest and slowest cases

`.claude/skills/tern/apple2.md`, section 11, the "On a II+" item.

It gives `game.tern` three joystick positions on a II+: 20,429 cycles a tick centred, 20,430 held left and 20,989
held right ("about 49 a second"), plus 18,957 with no joystick. I measured about 450 to 510 ticks of each position
over 600 frames. The joystick was centred at startup, then held, and the count started at the 20th tick:

| Joystick on a II+ | Cycles a tick | Ticks a second |
|---|---|---|
| Centred | 20,429 | 50.0 |
| Left, or up | 20,426, 20,424 | 50.0 |
| Right, or down | 21,153, 21,180 | 48.3, 48.2 |
| Right and down | 21,194 | 48.2 |
| **Left and up together** | **19,011** | **53.7** |

Left and up together is the case to add: both timers stop early, so the read is short, and the game runs about 7%
fast. Right is also a little slower than the page says. I did not find out why its 20,989 differs; a run that
includes some ticks from before the joystick was held would average lower. The page already says that a fixed delay
is right only while ticks take about the same time, and this example shows it well. Give the range, about 48 to 54
ticks a second. The other figures I checked there match, including 22,534 with `DELAY = 84` and no joystick's
18,957.

### 2. Suggestion: on a II+, the page's delay cannot count the seed as the page says

`apple2.md`, sections 7 (`wait_tick`) and 8 ("A random seed").

Section 8 says to call `count_wait()` in each pass of every wait, on every machine. On a II+, section 7's
`wait_tick()` has no passes: it makes one call to `apple2.wait(79)`, which takes 16,682 cycles. Someone who uses
both examples can count only once a tick there, so presses in the same tick share a seed. That is the weakness
section 8 warns about. smashy smashy's `pass()` avoids it with many short waits.

Say that the II+ delay must be a loop of short waits with `count_wait()` in it, or make `pace.tern` do that. If
`pace.tern` changes, measure its II+ numbers again.

### 3. Suggestion: the band scroll swaps colours

`apple2.md`, section 5, `scroll_band`.

The example moves a band one byte to the left. Earlier, the same section says that the same byte one column over
swaps its colours. So a scroll by one byte swaps violet with green and blue with orange. The scroll text does not
say so. Add that it suits white pictures, and that a coloured one must move 2 bytes at a time.

### 4. Suggestion: small corrections to the page

`apple2.md`, the introduction and section 6.

- **The mask's edge.** "A black edge one pixel wide" is only to the left and right: `spread()` works along a line,
  so there is no edge above or below.
- **The palette bit.** The advice for a blue or orange image (add `$80` to entries of `OPAQUE`) works only for the
  third method, but it follows "None of the three changes bit 7". Say that it is for the third. For masks, `PRE`
  needs the bit in the bytes that have pixels.
- **The AppleWin commands.** The two direct ones have no `-conf`, so they do not use the portable settings that
  `CLAUDE.md` asks for. Add it, or say that the settings will be the ones AppleWin has saved. A relative disk path,
  as in the page, does work (I tried one with `-conf`).

### 5. Suggestion: an error while comparing a shot can be hidden by the time limit

`tests/Tern.Compiler.Tests/Programs/ValidationTests.Apple2.cs`, `RunScript`.

I found this by reading the code and did not reproduce it. If `line(text)` throws, for example because
`Png.Read` cannot read a shot, the reading task ends and nothing reads the script's output any more. The test sees
the error only at `reading.Wait()`, after the script exits. Up to 100 "saved ..." lines may be more than the output
pipe holds. The script would then block, and the test would report "did not stop within 6 minutes" and never show
the real error. Even if the script does not block, the test still waits for all its shots.

This cannot turn a failure into a pass. A simple fix is to catch the first error in the reading task, keep reading,
and throw the error after the script stops. For the check, an error could also write the `.stop` file.

### 6. Suggestion: a gap between polls is over the limit (follow-up finding 3, open)

`examples/smashy-smashy/src/nav.tern`, `decide()`; `apple2/video.tern:571`.

The follow-up review measured a 4,580-cycle gap in play on a IIe, and the limit is 4,550. The status now gives that
number, but the comment in `video.tern` still says 4,299. Nothing has been done in the code. A poll after
`find_hideout` would split the gap. The rest of the advice also still applies: add a poll after `input.read()`, play
a later level in the sprite test, and correct the comment. Check that the C64 and Atari builds stay byte for byte the
same.

### 7. Suggestion: correct the II+'s speed range (follow-up finding 4, open)

`docs/status.md`, question 194 and the fixes' entry; `gaps.md`, "Apple II review fixes".

The follow-up review measured 49.5 to 52.6 ticks a second. The skill's page gives that range, and the status says it
replaces 50.2 to 50.6. Put it in question 194 itself, since the developer decides from that, and in `gaps.md`.

### 8. Suggestion: test the game's joystick limits (follow-up finding 5, open)

`examples/smashy-smashy/src/apple2/input.tern`, `read_stick()`.

The suite still tests only the centre and the end values, and the joystick has not been tried in AppleWin. Test
values on both sides of the two limits, and one axis stopping before the other. The scratch test of the page's
`controls.tern`, described below, could be a starting point. It did not test the game's own `input.tern`.

### 9. Suggestion: "noise" repeats the same clicks on every tick (follow-up finding 6, open)

`examples/smashy-smashy/src/apple2/sound.tern`, `noise()`.

The code has not changed, and I did not listen to it. The skill's page now gives the fix as advice: "keep a position
that moves on from burst to burst". The game should do the same. Listen to it before and after.

## Earlier must-fix items

Both are fixed:

- **1, the AppleWin check: fixed.** It waits for the page, with a shot every 3 s for up to 5 minutes, and stops
  after the first match. A slow run passes only if a shot matches. By reading the code: if none does, the test fails
  and keeps the shots, and its message says how to tell if AppleWin was too slow. A bad capture with the wrong size
  or contents does not match, and the next shot is compared (finding 5 covers one that cannot be read). The
  script's limit is now 6 minutes for this check and still 2 for the others. The results are recorded, and so is
  what is not known: why AppleWin slows down by itself, and why one match had 0.61% of its pixels different. I saw
  no difference like that in my 4 runs. A new expected picture is still one shot at 31 s, and the comment says to
  look at it.
- **2, the skill's page: fixed.** `apple2.md` is as full as `atari.md`, and `SkillTests` checks its examples and tool
  output. Its smashy smashy numbers that I checked against `gaps.md` and the follow-up review match. That includes
  the numbers the review fixes changed.

The first review's two must-fix items were already fixed at the follow-up, and no game code has changed since.

## Checked on the skill's page

- **Timing.** In AppleWin on an enhanced IIe, `frame.tern` prints `266 733`, as the page says. From the listings, its
  loops take 17 cycles a pass, with 4 more at each carry, and `read_stick`'s loop takes 34 cycles.
- **Sprites.** On all 7 shifts and 3 backgrounds (black and two random), the masked and table-shifted methods left
  the same bytes on their lines, and all the image's pixels were on. On black, no other pixels were on.
- **Whole-screen code.** `clear_fast` clears all 7,680 bytes on show and none of the page's others. `scroll_band`
  moves lines 64 to 79 as described and changes no other line on show.
- **The game's picture.** With a changing joystick script on a IIe, I checked both pages every fifth tick over 2,000
  frames (1,658 ticks). Each had 56 pixels on every time, the number in one ship, so no extra pixels were left.
- **The game's speed and limits.** On a IIe, every tick was drawn and took 20,436 cycles on average, in all 6
  set-ups: no input, each of the four arrow keys held, and a centred joystick. The four arrow keys on a IIe and all
  8 joystick directions on a II+ took the ship to the right limits.
- **The joystick's limits in `controls.tern`.** On a II+ in the harness, left and up ended at 63 or 64, and right and
  down started at 195 to 197, with the other axis at 0, 128 or 255. That fits the intended 64 and 192, and an axis
  that stopped early did not change the other's direction.
- **Overlays.** In `tern run`, loading the example's overlay again after two calls reset its variable: one more call
  gave 1. This agrees with spec 8.5.
- **Pictures.** The tile's frame, the sprites drawn over one another, the lo-res colours and the ship look as
  expected in AppleWin.

I did not check COUT's 127 cycles a character. The memory and tone figures and the sizes in the sprite table are
right by calculation. The `apple2.wait` time is right by the library's formula for it.

## Provisional choices

Questions 194, 196, 197 and 198 are still not blocking, and none is costly to undo. These commits add no
provisional choice.

## Done when

The roadmap's Apple II items and the parts of V1's "done when" that apply to this batch. The first review has the
details for the items these commits do not change.

- [x] What fits was measured first, and nav's tables did not need slimming
- [x] Software sprites, shifted through tables, in plain Tern and measured against assembly
- [x] The lo-res title, and the title and pages as an overlay (loading: question 197)
- [x] The actors jitter and the speaker thumps in place of the shake (in the code; not heard)
- [ ] Speaker sound: built, but no one is recorded as having heard it. This needs the developer to listen; it does
  not block the merge, as the code has no known fault but finding 9's repetition
- [x] One logic step a tick, whatever the drawing rate (a II+'s speed is an estimate, question 194; see finding 6
  for the IIe)
- [x] The random seed, on both machines
- [x] A counted number of rebuild slices each tick (question 189)
- [x] The Apple II known result in the harness, on a IIe and a II+
- [x] The AppleWin screenshot check, also with AppleWin slowed down on purpose
- [x] The same levels and route tables on the C64, the Atari and the Apple II (the NES comes with its batch)
- [x] The example builds for the Apple II with no warning, and the README gives the build and run steps
- [x] Gaps 6-9 are recorded; a spec session still has to sort them
- [x] The skill's Apple II page
