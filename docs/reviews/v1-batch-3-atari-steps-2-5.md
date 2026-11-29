# Review: V1 batch 3, smashy smashy on the Atari, steps 2-5 (merged before review)

The developer merged `v1-smashy-atari` into `main` twice for a demo before it was reviewed: `6625908` and `7314f7b`
("work in progress, not reviewed"). This review covers what those merges brought in since the interim review
(`v1-batch-3-atari-step-1.md`, branch at `52bd2f8`): commits `4f22ff1` to `a3a649e`. The developer asked for it on
2026-11-29. Those commits are:

- the step 1 review's fixes (`4f22ff1`)
- the sprites and popups (step 2)
- the title and attract pages (step 3)
- the test harness's Atari chips and the Atari known result (step 4)
- the frame time (step 5, and the questions 190-191 decision built)
- the fixes for problems the developer found by playing: sprites on the title, a hang leaving the title, sprites
  through READY?
- the treasure marks

The batch changes `validation/`, the test harness (`AtariChips.cs`, `Run.cs`'s NMIs, `ValidationTests`),
`tests/tools/altirra-shot.ps1` and `docs/status.md`. There is no compiler or library change, so the benchmarks and
`SkillTests` do not move. One shared module changed: `levelgen.explore`, covered under "Checked and found right"
below.

## Verdict

**The merged code is sound. One must-fix item, in a test: the Altirra check is flaky.** I found no correctness
problem in the front end or the harness. I traced each place where main and the interrupts share state, and each is
safe (list below). The batch is not finished: the skill's Atari pages, the cross-machine known result and the move
to `examples/` are still to come (checklist). Nothing here needs undoing on `main`.

`dotnet test` on `v1-smashy-atari` (`a3a649e`, the coding worktree): 11,877 passed and 4 skipped (`TERN_COMPARE`
and the three `TERN_REAL` checks), plus 50 CPU tests. The status gives the same numbers. With `TERN_REAL=1`, the
Altirra check failed on its first run and passed on the second (finding 1).

## Findings

### 1. Must fix: the Altirra known-result check fails about half the time

`tests/Tern.Compiler.Tests/Programs/ValidationTests.cs`, `Smashy_smashy_shows_its_scoring_page_in_altirra`. The
test takes the screenshot 26 s after Altirra starts and expects the SCORING page, which shows from about 20 s to
32 s. If the first shot differs by more than 1%, it runs Altirra again with the same 26 s.

On the first of two runs here, both tries showed the **title** at 26 s, and 12.76% of the pixels differed. The
second run passed. The test's own comment says Altirra's start time varies (one shot at 15 s still showed the
title). The retry waits the same 26 s, so it fails whenever the slow start is systematic, as it is when the machine
is busy (here, just after a full build and test run).

A check that fails half the time is not a known result (roadmap V1: "gives its known result ... on its emulator(s)
with `TERN_REAL=1`"). The shot needs to stop depending on how long Altirra takes to start. Any of these would work:

- take shots at several times across the page's 12 s (for example 22, 25, 28 and 31 s) in one Altirra run, and
  pass if any one matches
- use a later page that stays up longer, if there is one
- make `altirra-shot.ps1` wait until the program has started, then count the seconds (for example, wait for the
  window's first non-black frame)

The first is the smallest change: `altirra-shot.ps1` already captures with `PrintWindow`, which does not need the
window in front, so taking several shots costs little.

### 2. Suggestion: the README's description of the Atari harness is out of date

`validation/c64/smashy-smashy/README.md`, the paragraph on the Atari known result. It says `AtariChips` gives "the
joystick through STICK0/STRIG0". Since the questions 190-191 build, the game's own immediate VBI replaces the OS's,
and `atari/input.tern` reads `PORTA` and `TRIG0`. `AtariChips` provides both, so the test is right; only the README
is stale. It should name the chips, or both.

### 3. Suggestion: `AtariChips`' vertical scroll has no test of its own

`tests/Tern.Compiler.Tests/Harness/AtariChips.cs`, `ReadDisplayList`. The line counting for rows with bit 5 set is
what places smashy smashy's DLIs during the shake:

- the first scrolled row shows lines VSCROL to the end
- the row after the last scrolled row shows lines 0 to VSCROL

I checked the counting by hand against the game's comments, and it matches. With VSCROL 2, the HUD's DLI comes on
line 31 and playfield row 0's on line 45. With VSCROL 0, row 0's comes on line 47, and the screen is 201 lines tall
either way. But only the 2,500-frame known result exercises this code, and that test would not say what went wrong.
`AtariChips_raises_the_vertical_blank_and_the_display_lists_interrupts` could get a second display list with
scrolled rows, run once with VSCROL 2 and once with VSCROL 0, with the DLI lines as above.

### 4. Suggestion: `sprites.place`'s entry-limit test can never fail

`validation/c64/smashy-smashy/src/atari/sprites.tern:304`, `else if e != ent_base + ENTRIES`. The test can never
be false. An entry is a part after the first one in its slot:

- if both popups are shown, there are 10 parts and at least 2 slots in use (each popup needs two), so at most 8
  entries
- otherwise there are at most 6 parts and at least 1 slot, so at most 5 entries

`ENTRIES` is 12. If the limit were ever reached, the object would be drawn in a slot that no DLI moves to it, and
it would show at another object's position. Either drop the test, or set `ENTRIES` to 8 with a comment saying why
8 is the most.

### 5. Suggestion: the four Atari game runs make up most of the suite's time

`Smashy_smashy_plays_a_scripted_game_on_the_atari` (2,500 frames) and the three regression runs together run about
6,000 emulated Atari frames:

- no sprites on the title, up to 4,000 frames
- DLIs with no group, 1,200 frames
- READY?, about 700 frames

The suite took 59 s here (the status says about 43 s), and `CLAUDE.md` still says "about 2 seconds". The DLI test
needs only a few frames of play once it turns the bits on: 400 frames instead of 1,200 would test the same thing.
`CLAUDE.md`'s figure should be updated by its owner.

### 6. Suggestion: a garbled path in the status

`docs/status.md`, "Fixed: HOW TO PLAY's sprites through READY?": `C:\claude-human-feedbacktari-smashy-smashy-start.png`
has lost a `\a`, probably from `...feedback\atari-...`.

## Checked and found right

- **The step 1 review's findings:**
  - finding 1: the DLI tells the HUD's interrupt from the others by `VCOUNT` (below 19), with no flag
  - finding 2: `chbase` is stored directly
  - finding 3: one byte count, with its meaning given
  - finding 4: the build test checks `sprites.pm` on a 2 KB boundary
- **Main and the interrupts:**
  - `owed -= 1` compiles to `dec video.owed`, a single instruction, so a VBI cannot come between its read and its
    write. A VBI between the `dec` and `frame_ready = false` can only start a rebuild slice while a tick is owed,
    which the comment allows.
  - `render()` sets `ready = false` before it writes the copy that is not on show, and sets `ready = true` only
    after. `vbi()` swaps copies only when `ready` is true, so a VBI during `render()` never shows a half-drawn copy.
    The DLI reads only the copy on show.
  - `sound.play` writes one byte, `request`.
  - `atari.set_dli` turns DLIs off while `VDSLST` changes, so switching between `dli` and `title_dli` never jumps
    through half an address.
  - The compiler's report lists no function reachable from two roots.
- **Leaving the title** (`set_game_mode`): `title_mode` is cleared first, then the title's DLI bits, then the
  game's DLI is installed. The DLI also gives up when it finds no group, before it reads its tables. The guard test
  turns every row's DLI bit on in each frame, and the stack stays shallow.
- **The slot rule:**
  - `need_row = (top - LATE_LINES) >> 3` is the object's own row when its top is at line 4 or lower in that row,
    and the row above when its top is in lines 0-3.
  - A second object in a slot has `need_row` at least one more than the first object's last row, both top-down and
    bottom-up. So its DLI comes at the end of the first object's last row or later, and `need_row - 1` never wraps
    to 255.
  - The groups' rows come in increasing order with no repeats, and `ALWAYS_ROW` gets its group in the right place.
  - `dli_bits` reaches row r's instruction at `dl_row0 + r + 2` for r > 0, which is `dlist[10 + r]`, as
    `set_game_mode` writes it.
  - `draw_parts` does every clear before any draw. Parts in one copy never overlap, since objects that share a slot
    have no character row in common.
  - An actor at the lowest place it can reach (y 176, standing on the floor, during a shake) ends at line 231, so
    its writes stay inside its own 256-byte page of player-missile memory.
- **The display list against the comments:** with VSCROL 2, the HUD's DLI is on line 31 (VCOUNT 15), playfield row
  0's on line 45 and `TOP_LINE` is 38. With VSCROL 0, they are on lines 31 and 47, and `sprites.dy` is 2. The floor's
  DLI is at the end of row 21, so tile row 11 is blue.
- **`frame_lines`:**
  - On PAL, VCOUNT 95 gives 254 and VCOUNT 96 or more gives 255.
  - On NTSC, VCOUNT 115 gives 255, and lines 248-261 count from 0 without the reserve, as the comment says.
  - `NTSC_RESERVE` makes rebuild slices start only until line 174.
- **`AtariChips`:**
  - the VBI at line 248, and the DLIs on the last line of each instruction with bit 7
  - jumps (`JMP`) and the wait for the vertical blank (`JVB`) in the display list
  - `LMS` skips its address
  - the OS stub's entry, `SYSVBV` and `XITVBV` push and pull A, X and Y in the OS's order
  - `Run` takes the NMI whatever I is
  - `RANDOM` gives the next byte of a fixed sequence on each read, so the seed does not move when the program's
    timing changes
- **The shared `levelgen.explore` change:** at column 0, `left_covered` starts false (`c != 0 && ...`), so skipping
  the `rise - 1` read cannot change the result. The same holds for the right edge. The C64 known result is
  unchanged (`Smashy_smashy_plays_a_scripted_game` passes).
- **The regression tests** are each backed by a run that fails without the fix: 70 bytes of sprites on the title,
  600,265 reads outside the array, 3 sprites during READY?. The title test's game really is a game: the script
  fires at frame 150, before the attract pages.
- **The treasure marks** are made at compile time (`marked_row`). They change only rows 0-1 of each treasure's top
  two characters.

## Checklist (roadmap V1, the Atari batch)

| Item | State |
|---|---|
| C64 port split with platform folders; C64 known result kept | done (step 1; the `levelgen` guard keeps it) |
| 7 moving objects on 4 players: player-missile graphics with DLIs, or software sprites, whichever measures better | done: player-missile graphics, 8 objects on 5 slots. Software sprites were ruled out by the character budget (117 of 128 used, about 9 per object), not built and measured; the reasoning is recorded in the status and `gaps.md` |
| The shake through `VSCROL` | done |
| POKEY for sound | done in code; the status (step 1) still says "not heard yet". The developer has played since, so the status should say whether the sound was heard |
| Frame time (questions 190-191): owed ticks, PAL's 50 ticks on NTSC, the game's own immediate VBI, `render()` in plain Tern | done |
| Optional follow-ups (chained DLIs, values loaded before `WSYNC`, ...) | not done, recorded as optional (allowed) |
| The map rebuild's budget from `VCOUNT` (question 189) | done: `frame_lines`, `NTSC_RESERVE`, measured in Altirra |
| Known result in the test suite's emulator | done (`atari-frame-2500.txt`) |
| Altirra screenshot with `TERN_REAL=1` | built, but flaky (finding 1) |
| Cross-machine known result (generated levels, route tables) | not yet (waits for the Apple II batch, or a C64-against-Atari check) |
| The skill's Atari pages, as full as the C64's | not yet (the status's next step) |
| Gaps logged in `gaps.md` | done (gap 5 and the step notes); gap 5 waits for a spec session to sort it |
| `examples/smashy-smashy/` with README | after the last platform batch (roadmap) |
