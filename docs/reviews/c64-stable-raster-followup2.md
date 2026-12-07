# Review: C64 stable raster (second follow-up)

Branch `c64-stable-raster`, head `06c024e`, after the follow-up review (`docs/reviews/c64-stable-raster-followup.md`, ready at `0e4c748`). New since then: `4f022fd` ("raster.tern uses c64.stable()", the developer's request, status item 5) and `06c024e` (undoes a stray edit in `status.md`). Roadmap "C64 stable raster"; decisions 2026-12-02 and 2026-12-07; spec 10.1.

## Verdict

Verdict: ready

The new commit changes only `examples/c64/raster.tern`, its harness test, a new `TERN_REAL` test and `status.md`; the library, compiler and `bars` are untouched. `dotnet test` passes in the coding worktree: 12,324 compiler tests passed, 18 skipped (the new VICE test is the 18th); CPU tests pass. With `TERN_REAL=1`, `Raster_example_has_straight_edges_in_vice` and `Raster_example_cycles_the_border_colors_from_its_interrupt` both pass. No benchmark or skill output moved.

## What was checked

- **Bad lines.** Interrupts on 48 + 24k (low bits 000), the next line 001, the store's line 50 + 24k (010). With vertical scroll 3 the bad lines end in 011, so none of the three is one, for every k from 0 to 7 (48 to 216). `main` now sets `control1 = $1B` itself, so the reasoning does not depend on the KERNAL's value; bit 7 (raster bit 8) is still 0.
- **Code shape.** Compiled `raster.tern`: the handler saves the registers, `jsr c64.stable`, then `lda color` / `sta $D020` (3 + 4 cycles), so the store lands on cycle 15 when `stable()` returns on cycle 9, as the comment says. The `indexed match` after `if band == 8` uses `tax` on the A left by `lda band` or `lda #0`; both paths hold `band`, so that is right.
- **First frame.** `main` sets `color = RED` and the raster line to 48 with `band = 0`, so the first band gets red and the order is unchanged; the harness test checks every store's colour and its (line, cycle) over 6 frames on `C64Chips` with exact timing.
- **VICE test.** It leaves out the text area and requires colour changes only on shot rows 34 + 24k (raster 50 + 24k), at x 24-25, in two shots at different times. Run here; it passes.
- **Comments.** The new header comment in `raster.tern` matches the code (the two lines before each band, cycle 15, the bad-line rule). The skill page (`.claude/skills/tern/raster.md`) does not describe `raster.tern` as unstable.

## Findings

None.

For the spec session (not a finding on this branch): `docs/guide/06-c64.md:114` and `:137` point to `raster.tern` without saying it is stable now, as `status.md` notes.

## Earlier reviews' items

- First review, finding 1 (must fix), the usage example on a bad line: still fixed (`c64.tern` unchanged since `0e4c748`).
- First review, finding 2 (suggestion), `stable()` recorded as changing only A: still fixed.

## Provisional choices (question 214, not blocking)

Unchanged: return on line N + 2 against spec 10.1's wording, `set_irq` keeps `irq_handler`, PAL only, line 255 and sprites. None is costly to undo.

## Done when

- [x] `c64.stable()`, an `interrupt fn` part the handler calls first, the handler installed with `set_irq` after `kernal_off()`.
- [x] No `align` for code; timing does not depend on placement; a test builds it at several placements, one of them straddling a page, and finds the same cycle.
- [x] `C64Chips` has bad lines and the cycle within the line; a test checks the handler's first store lands on the same cycle in every frame and on bad lines.
- [x] The skill has a page on raster timing (bad lines, entry jitter, side-border writes, the routine).
- [x] `bars` is unchanged.
- [x] `examples/c64/stable.tern` uses the routine and is checked in VICE; `raster.tern` now does too.
