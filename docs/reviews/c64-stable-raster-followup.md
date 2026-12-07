# Review: C64 stable raster (follow-up)

Branch `c64-stable-raster`, head `0e4c748` ("C64 stable raster: review fixes"), after the first review (`docs/reviews/c64-stable-raster.md`, not ready). Roadmap "C64 stable raster"; decisions 2026-12-02 and 2026-12-07; spec 10.1.

## Verdict

Verdict: ready

The fix commit fixes the must-fix item and the suggestion, and changes nothing else (`c64.tern` and `status.md` only). `dotnet test` passes on the branch in the coding worktree: 12,324 compiler tests passed, 17 skipped; 51 CPU tests passed. No benchmark or skill output moved.

## Earlier review's items

- **Finding 1 (must fix), the usage example on a bad line: fixed.** `src/lib/c64/c64.tern:204-205` now puts the interrupt on line 100 (`$64`, low bits 4) and says it returns on line 102. With the KERNAL's scroll of 3, neither 100 nor 101 is a bad line, and 102 is not either, as the routine's rules require. "written on cycle 14" matches the skill page's figure for `lda #` / `sta abs`.
- **Finding 2 (suggestion), `stable()` recorded as changing only A: fixed.** The last two `nop`s are now `ldx #0` / `ldy #0` (`c64.tern:246-247`). Each takes 2 cycles like a `nop`, so the second interrupt still comes at most one cycle late. The comment says why they are there. Compiled `examples/c64/stable.tern`: the listing now shows `asm: reads A, changes A X Y Z N I, reads c64.vic, writes c64.vic` for `stable()`. The timing tests (the same cycle in every frame, on bad lines and at every placement) still pass.

## Findings

None new.

## Provisional choices (question 214, not blocking)

Unchanged since the first review: (1) return on line N + 2 against spec 10.1's wording, (2) `set_irq` keeps `irq_handler`, (3) PAL only, (4) line 255 and sprites. None is costly to undo, so none is a must-fix. Question 214 stays for the spec session.

## Done when

- [x] `c64.stable()`, an `interrupt fn` part the handler calls first, the handler installed with `set_irq` after `kernal_off()`.
- [x] No `align` for code; timing does not depend on placement; a test builds it at several placements, one of them straddling a page, and finds the same cycle.
- [x] `C64Chips` has bad lines and the cycle within the line; a test checks the handler's first store lands on the same cycle in every frame and on bad lines.
- [x] The skill has a page on raster timing (bad lines, entry jitter, side-border writes, the routine).
- [x] `bars` is unchanged.
- [x] `examples/c64/stable.tern` uses the routine and is checked in VICE (the coding session reports that the `TERN_REAL` check passes after the fixes; the first review reran it before the fixes, and the fixes change no cycle count).
