# Review: C64 stable raster (third follow-up)

Branch `c64-stable-raster`, head `e91c40d`, after the second follow-up review (`docs/reviews/c64-stable-raster-followup2.md`, ready at `06c024e`). New since then: `2676a29` (merges `main`, which has decision `8b542e2`), `0ede682` (`stable()` returns at the start of the horizontal blank) and `e91c40d` (status). Roadmap "C64 stable raster" (its done-when now asks for straight edges at both borders); decisions 2026-12-02 and both of 2026-12-07; spec 10.1.

## Verdict

Verdict: ready

The change does what decision `8b542e2` asks. `stable_second` waits 47 more cycles with straight-line code (six `pha`/`pla` pairs, 42; `bit $00`, 3; `nop`, 2), so the handler resumes on cycle 56 of line N + 2 instead of 9; `lda #`/`sta` writes on cycle 61 and `lda var`/`sta` on 62, both after the 6569's last visible pixel ($17C, a store on cycle 60), and a second store lands on cycle 4 or 6 of N + 3, before its first visible pixel. `main` is an ancestor of the branch. `dotnet test` in the coding worktree: 12,324 compiler tests passed, 18 skipped; 51 CPU tests passed. With `TERN_REAL=1`, `Raster_example_has_straight_edges_in_vice` and `Stable_example_has_straight_edges_in_vice` both pass here. No benchmark or skill tool output moved.

## What was checked

- **The wait.** 47 cycles counted by hand; every instruction is implied or zero-page, so no page-crossing penalty exists and the placement test (now covering `stable_second` + 56 bytes, the longer stage) is still meaningful. `pha`/`pla` only touch A and the stack, and `stable()` is already recorded as changing A, X and Y.
- **Bad lines.** The rule is now N, N + 1, N + 2. `raster.tern`: interrupts on 47 + 24k (low bits 111), then 000, 001; with scroll 3 the bad lines end in 011, so none is one for k = 0..7, and the band's line 50 + 24k (010) is not one either. `stable.tern`: 52 + 8k (100, 101, 110), bars on 55 + 8k (111). The skill's `bars.tern`: 100-102, with bad lines 99 and 107. The harness test's `$40` case puts a bad line on N + 3 (`$43`): both stores still land in the blank, since the CPU is stopped only from cycle 11. `$41` was dropped correctly (its N + 2 is now `$43`).
- **Visibility arithmetic.** The test's `Visible(cycle) = 8·cycle − 96` matches the VICE measurement (cycle 35 → x 184; cycle 16 → x 32, the text area's first pixel) and maps the 6569's first and last visible X ($1E0, $17C) to −16 and 388. Cycle 61 → 392 and next-line cycle 4 → −64 are both outside.
- **VICE tests.** The raster check now requires each shot line's whole border to be one colour, and colour changes only on y 34 + 24k; per the status it fails on the old routine, so it does guard the developer's notch (`C:\claude-human-feedback\raster.png`). The stable check adds two plain shots and the row positions of the bar starts.
- **Comments and skill.** `c64.tern`, both examples' headers, and `raster.md` (section 1's table with the blank, section 4, the rules) match the code and the harness tests. Spec 10.1 on `main` already describes the new return; its "the exact return cycle is given here when it is built" is the spec session's to fill (status gives cycle 56).

## Findings

1. **Suggestion.** `src/lib/c64/c64.tern:225` (and spec 10.1, `raster.md` section 4's rules) forbid interrupt line 255 because `inc $D012` does not carry into `$D011`, but line 311, PAL's last, fails the same way: `$D012` = `$37` with bit 8 set, `inc` gives compare 312, which never comes. The second interrupt never arrives, the `nop`s fall through, `stable()` returns with `$FFFE` still pointing at `stable_second`, and no raster interrupt comes again (the compare stays 312). Failing case: `c64.vic.raster = 311` with a handler that calls `c64.stable()`. Not new in this change; a sentence in the comment and skill ("nor 311") fixes it, and question 214's line-255 point is where the spec session would record it.
2. **Suggestion.** Wording and wrapping left by the edit. `c64.tern:201-202` says `stable()` "returns on cycle 56 … at the start of the horizontal blank", while `raster.md`'s own table (section 1) puts cycles 56-60 in the right border and the blank at 61-62; say that it returns so that a store made at once lands at the start of the blank, as spec 10.1 does. Lines left unwrapped: `.claude/skills/tern/raster.md:60` (166 characters) and `:90` (132), `c64.tern:225`.

## Earlier reviews' items

- First review, finding 1 (must fix), the usage example on a bad line: still fixed; the example now uses line 100, back on 102 at cycle 56, and 100-102 are not bad lines.
- First review, finding 2 (suggestion), `stable()` recorded as changing only A: still fixed (`ldx #0` / `ldy #0`).
- First and second follow-ups: no findings.

## Provisional choices (question 214, not blocking)

- Return on cycle 56 rather than 55, so that `lda #`/`sta` clears the real VIC-II's visible width and not only VICE's shot: correct by the arithmetic above, and cheap to change (one `nop`).
- Unchanged: `set_irq` keeps `irq_handler`, PAL only, line 255 (see finding 1) and sprites. The return-line point is now settled by decision `8b542e2`. None is costly to undo.

## Done when

- [x] `c64.stable()`, an `interrupt fn` part the handler calls first, installed with `set_irq` after `kernal_off()`, returning at the start of the horizontal blank at the end of N + 2.
- [x] No `align` for code; timing does not depend on placement; a test builds it at several placements, one of them straddling a page, and finds the same cycle (range extended to the longer second stage).
- [x] `C64Chips` has bad lines and the cycle within the line; a test checks the handler's first store lands on the same cycle in every frame and with bad lines near (before, and on N + 3).
- [x] The skill has a page on raster timing (bad lines, entry jitter, side-border writes, the routine), updated for the blank.
- [x] `bars` is unchanged.
- [x] `stable.tern` and `raster.tern` use the routine; their edges are straight in VICE at both borders (both `TERN_REAL` checks pass; the raster check requires each border line to be one colour).
