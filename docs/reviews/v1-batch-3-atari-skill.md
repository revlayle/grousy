# Review: V1 batch 3, smashy smashy on the Atari: the review fixes and the skill's Atari page

Branch `v1-smashy-atari` at `30515c3`. Everything before it was merged into `main` and reviewed in
`v1-batch-3-atari-steps-2-5.md`. This review covers the three commits since then:

- `bc491e5`: the fixes for that review (the Altirra check, the README, a VSCROL test for `AtariChips`, `ENTRIES`, the
  shorter DLI test)
- `7d8711a`: the skill's Atari page, `.claude/skills/tern/atari.md`, and `SkillTests` compiling a page named after a
  target for that target
- `c467541`: the status

`30515c3` merges `main` in. There is no compiler or library change, so the benchmarks do not move.

## Verdict

Verdict: not ready

**The review fixes are right, and the earlier must-fix is fixed. The skill's page is good and checked, but it leaves
out one item the roadmap names, and it gets one register wrong.**

- The Altirra check passed twice with `TERN_REAL=1`. The second run had the full suite running beside it, which is
  the load that made it fail last time.
- The page's numbers hold up. I recomputed the frame table, the DLI handler's 44 cycles, the compiled sprite's bytes
  and cycles, the player-missile memory map and the joystick program's limits, and each one is right.
- Must fix 1: the roadmap asks for "DMA per mode", and the page measures only modes 2 and 4.
- Must fix 2: the page says `AUDC`'s bit 4 is part of the distortion. It is not: bit 4 is volume-only mode.

`dotnet test` on the branch (the coding worktree): 11,880 passed and 4 skipped (`TERN_COMPARE` and the three
`TERN_REAL` checks), 50 CPU tests, 28 s. These are the status's numbers.

## Findings

### 1. Must fix: the page gives the DMA of modes 2 and 4 only, and the roadmap asks for each mode

`.claude/skills/tern/atari.md`, section 2. Roadmap V1 (Atari) lists "DMA per mode" among the page's subjects, and
the 2026-11-23 decision says "what each ANTIC mode's DMA leaves the CPU per line and per frame". The table measures
these:

- no DMA
- modes 2 and 4 at three widths
- mode 4 with players

It says nothing about these modes:

- the other character modes: 3; 5, mode 4 at double height; 6 and 7, 20 columns
- the bitmap modes: 8 to F. Mode D or E, 160 pixels in 4 colours, is the usual game screen when the game does not
  use character tiles. Mode F is hires.

A reader choosing a screen mode cannot tell from the page what modes 5, 7, D or E leave. The fix is small:

- `frame.tern` already measures any list, so measure modes 5, 7, D, E and F in Altirra on PAL and NTSC
- or take the rest from the Altirra Hardware Reference Manual, as the page does for its per-line figures, and say
  which numbers were measured
- write it as one table: the mode, its bytes a row, its lines a row, and the cycles left a frame

### 2. Must fix: `AUDC`'s bit 4 is not part of the distortion

`atari.md` section 9: "a control byte (`audc1`-`audc4`: distortion in bits 4-7, `$A0` a pure tone, and volume in
bits 0-3)". On POKEY:

- the distortion is bits 5-7
- bit 4 is volume-only mode: the channel puts out its volume level as it is and ignores the divider, which is how
  sampled sound is played

So a reader who writes `$B0` to get "another distortion" gets a silent channel or a click. `$A0` as a pure tone is
right. The library comment has the same error (`src/lib/atari/atari.tern:50`, "channel 1 distortion (bits 4-7)").
The library is the coding session's, so it can fix both in one commit.

### 3. Suggestion: the OS also skips the deferred VBI when the interrupted code had IRQs masked

`atari.md` section 7: "The OS skips it when the interrupt came during time-critical I/O". The library comment at
`atari.tern:218` says the same. The OS's stage 1 also leaves without stage 2 or the deferred VBI when the interrupted
code had the I flag set: it tests the P byte the NMI pushed. That covers an IRQ handler, or code between `sei` and
`cli`. A VBI handler can rely on this skip.

Two of the page's examples depend on the deferred VBI running every frame:

- `rows.tern` resets its row counter there. After a skipped frame, the next frame starts at row 24 and reads
  `ROW_COLOR` past its end.
- `chain.tern` reinstalls its first handler there. After a skipped frame, row 0's DLI runs `ground()`.

The page could say both conditions. It could also tell a scheme that must not lose a frame (counters reset per
frame, chained handlers) to reset in the immediate VBI, or to bound its counter. Check the I-flag test against
AltirraOS and the Hardware Reference Manual before writing it.

### 4. Suggestion: the page and the library disagree about keys under the immediate VBI

- `atari.md` section 7: "The immediate VBI ... Keys still work: an IRQ sets `atari.ch`".
- The library's comment on `set_vbi_immediate` (`atari.tern:243`): "keys and controllers are not read".

The keyboard IRQ does store `CH`. But the OS counts its key debounce down (`KEYDEL`) and its auto-repeat (`SRTIMR`)
in the VBI's frame work. Without the frame work, a second press of the same key may be ignored, and keys do not
repeat. Check it in Altirra, then make the two say the same thing.

### 5. Suggestion: attract mode starts after about 11 minutes on PAL

Section 7: "has its colors cycling after about 9 minutes". `ATRACT` counts once every 256 frames, and the colours
start cycling at 128, which is 32,768 frames:

- 9.1 minutes on NTSC
- 10.9 minutes on PAL

Give both.

### 6. Suggestion: fine scrolling has no Tern example

Section 6 explains `hscrol` and `vscrol` in prose. The only example is the coarse scroll. The decision asks for each
subject "as Tern with its cost". A short `scroll_step()` would show what the prose describes: `hscrol` decremented
each frame, and a coarse step with `hscrol` reset when it wraps. `tern bench` would give its cost on the frames
with a coarse step and on the frames without.

### 7. Suggestion: "No DLI on a text row's first line" reads oddly

Section 4. A DLI always comes on the last line of the row that has `DL_DLI`, so the reader cannot place one on a
row's first line. The decision means that the work after `WSYNC` falls on the next row's first line, which leaves
the CPU the fewest cycles. Say it that way: "the work after `WSYNC` runs on the next row's first line; keep it to a
few stores, or set the DLI a row earlier".

### 8. Suggestion: a missing shot gives an unclear failure

`ValidationTests.RunAltirra` skips its file check when it is given a list of times. If Altirra writes none of the
four shots, the failure comes from `Png.Difference`, a file-not-found exception, and not from "Altirra gave no
screenshot". Check that each `altirra-<s>.png` exists.

## Checked and found right

- **Earlier must-fix (finding 1, the flaky Altirra check): fixed.**
  - `altirra-shot.ps1` takes a list of times, counted from one stopwatch started before Altirra.
  - The test compares the closest of 22, 26, 30 and 34 s. `TERN_UPDATE_VALIDATION=1` writes the 26 s shot.
  - Passed twice here, once alone and once with the full suite running beside it (55 s).
- **Finding 3's test** (`AtariChips_shortens_the_first_and_last_rows_of_a_vertically_scrolled_area`): I worked out
  its expected VCOUNTs by hand.
  - VSCROL 2: the rows end on lines 37, 45, 53 and 56, which is VCOUNT 18, 22, 26 and 28.
  - VSCROL 0: they end on lines 39, 47, 55 and 56, which is VCOUNT 19, 23, 27 and 28.
  - Both match ANTIC's rule: the first scrolled row shows lines VSCROL to 7, and the closing row shows lines 0 to
    VSCROL.
- **Finding 4, `ENTRIES` 8:** the bound is right.
  - Both popups shown: 10 parts on at least 2 slots, so at most 8 entries.
  - One popup: 8 parts on 2 slots, so 6 entries.
  - Otherwise: 6 parts on 1 slot, so 5 entries.
  - Dropping the test cannot overrun the arrays. `GROUPS` follows from `ENTRIES`.
- **Findings 2, 5 and 6:** done as the status says. The no-group DLI test is now 400 frames, and the suite takes
  28 s.
- **`SkillTests`:** a page named after a target (`Platform.ByName`) compiles its blocks for that target. The console
  blocks name their own target. `atari.md` passes, its `lst` excerpt included.
- **The page's figures, recomputed:**
  - Frames: 312 × 114 = 35,568 and 262 × 114 = 29,868.
  - The counting loop: 1,867 × 17 = 31,739, 1,369 × 17 = 23,273 and 1,298 × 17 = 22,066, which matches the table's
    first, second and fifth rows.
  - The differences the page gives: screen 8,470; narrow 1,700; wide 1,530; players 1,200, which is 5 cycles on each
    of 240 lines; OS frame work 900 and 730.
  - Per line: 114 − 9 refresh − 40 font bytes − 5 players is about 60. A row's first line keeps under 10 with
    players and scrolling. `WSYNC` releases near cycle 105.
- **The DLI handler:** 20 cycles of body (the `lst` block), plus 24 for the pushes of A and X, the pulls and `rti`,
  gives 44. The NMI (7) plus the OS's `bit`/`bpl`/`jmp ()` (11) gives 18.
- **Player-missile memory:**
  - Single line: missiles at +$300, players at +$400, and line 32 is the first line of the normal screen.
  - Double line: missiles at +$180, players at +$200.
  - `sdmctl` $3E and $2E, `gractl` 3, `gprior` bits 4 and 5, and `hposp` 48 at the playfield's left edge.
- **The compiled sprite:** 5 loads and 11 `ldy`/`sta (zp),y` pairs give 98 cycles, plus the `rts` gives the bench's
  104. Its 55 bytes are 11 × 4 + 5 × 2 + 1.
- **The rest of the page:**
  - Section 1's list of registers with no shadow: `pmbase`, `gractl`, `hposp`, `sizep`, `hscrol` and `vscrol`.
  - The PAL test: `pal & $0E`.
  - The LMS offsets in `scroll.tern`.
  - `set_display_list`'s claim (DMA off while `SDLST` changes), against the library.
- **The joystick program:** x from 48 to 200 keeps an 8-clock player inside 48-207, and y from 32 to 216 keeps the
  7-line image inside lines 32-223. The `tern run` results follow from the start position, 124 and 120.

## Checklist (roadmap V1, the Atari batch)

| Item | State |
|---|---|
| C64 port split with platform folders; C64 known result kept | done (earlier reviews) |
| 7 moving objects on 4 players, measured choice | done: player-missile graphics, 8 objects on 5 slots |
| The shake through `VSCROL` | done; now also its own `AtariChips` test |
| POKEY for sound | done: heard by the developer in Altirra (2026-11-29: "the game's sound is loud and clear"); the status should record it |
| Frame time (questions 190-191) | done |
| Optional follow-ups (chained DLIs, values before `WSYNC`, ...) | not done, recorded as optional (allowed) |
| The map rebuild's budget from `VCOUNT` (question 189) | done |
| Known result in the test suite's emulator | done (`atari-frame-2500.txt`) |
| Altirra screenshot with `TERN_REAL=1` | done: passed twice, once under load (earlier must-fix fixed) |
| Cross-machine known result | not yet; waits for the Apple II batch (status) |
| Skill: Atari pages as full as the C64's: display lists, DMA per mode, DLIs, player-missile graphics, scrolling, POKEY, the VBIs, PAL and NTSC, each measured | mostly done: **DMA per mode is missing** (finding 1), AUDC wrong (finding 2); fine scrolling has no example (finding 6) |
| Report back what is wrong in guide 7.8 | done: question 192 (non-blocking, for the spec session) |
| Gaps logged in `gaps.md` | done |
| Move to `examples/smashy-smashy/` with README | not yet: the status's next step (the developer: after the Atari port) |
