# Review: C64 stable raster

Branch `c64-stable-raster` (4 commits from `main` at `da6ce80`, head `a2e0984`). Roadmap "C64 stable raster"; decisions 2026-12-02 and 2026-12-07; spec 10.1 (the `c64` table).

## Verdict

Verdict: not ready

The routine, the harness and the example do what the milestone asks: `dotnet test` passes on the branch (12,324 compiler tests, 17 skipped; 51 CPU tests), and with `TERN_REAL=1` `Stable_example_has_straight_edges_in_vice` passes (rerun for this review). Hand-counting the first stage from the example's listing (interrupt 7, prologue 15, `jsr` 6, first stage to `cli` 26) agrees with the tests: the `cli` ends by cycle 54 + entry delay, so the second interrupt is taken from the `nop`s 0 or 1 cycle after line N + 1 starts for entry delays up to about 10 cycles, a couple of cycles more than main's worst case. One must-fix: the library's own usage example puts the interrupt on a bad line, which the routine's rules forbid and which breaks it.

## Findings

### 1. must fix: `stable()`'s usage example in `c64.tern` uses a bad line

`src/lib/c64/c64.tern:204`: the comment's example says "its line in vic.raster: 99" and "back on line 101, cycle 9". Line 99 is `$63`, whose low 3 bits are 3, the vertical scroll after the KERNAL's start (and in every example and test on the branch), so it is a bad line, and the same comment says a few lines further down that the interrupt's line may not be one. On line 99 the VIC-II stops the CPU from cycle 11 to 54, in the middle of the handler's prologue, so the first stage reaches `inc vic.raster` on line 100: the second interrupt is set for line 101, the `nop`s run out before it comes, `stable()` returns to the handler, and the second interrupt then enters `stable_second` from wherever the program is, which pulls 3 bytes and does an `rts` through a return address that is not there. Someone copying the example gets a crash. Fix: use a line that is not a bad line with scroll 3 and whose next line is not one either, such as 100 (back on line 102), as the tests do, or 101 as `raster.md` does, and correct the "back on line" and cycle comments to match.

### 2. suggestion: `stable()`'s `asm` says it changes only A, but its second stage changes X and Y

`src/lib/c64/c64.tern:226-249`: the listing records `stable()` as "asm: reads A, changes A Z N I". `stable_second`, which runs inside it (entered by the second interrupt, so the compiler cannot see it), changes X (`ldx vic.raster`) and Y (`ldy #0`). No program goes wrong today, because a handler that makes a call saves all three registers. But the "Not scheduled" item from decision 2026-12-07, counting a `jsr`'s registers exactly in a handler's prologue, would then save only A in a handler such as the skill's `bar()` (which uses only A), and `stable()` would overwrite main's X and Y without any warning. Fix without changing the timing: replace two of the 12 `nop`s with `ldx #0` and `ldy #0` (also 2 cycles each, so the second interrupt is still at most one cycle late), so the compiler's record shows X and Y as changed, with a comment that says why.

## Provisional choices (question 214, not blocking)

- **(1) Return line N + 2, against spec 10.1's "the line after" and "about one raster line":** a wording question for the spec session; the routine cannot return on N + 1 with this method. Not costly to undo.
- **(2) `set_irq` keeps `irq_handler`:** every program that uses `set_irq` now has 2 more zero-page bytes, 4 more bytes and 6 more cycles, even if it never calls `stable()` (`language.md`'s `irq.tern` output moved `band` from `$0002` to `$0004`; no benchmark uses `set_irq`, so the baselines do not move). Cheap to undo, as the question says. Not blocking.
- **(3) PAL only:** documented in the library comment and the skill page. Supporting NTSC later adds code and does not change the interface. Not blocking.
- **(4) Line 255 and sprites:** documented limits.

None of these is costly to undo, so none becomes a must-fix.

## Other checks

- **Placement:** the routine has only straight-line waits; its one indexed form (`lda irq_handler,y` with Y = 0) never crosses a page, and `beq .next` branches to the next instruction. The placement test puts a page boundary at every byte of `stable()` and `stable_second` (more than 30 distinct addresses) and finds the same cycle each time.
- **Harness:** `Cpu6502.BusCycle` and the bad-line model are opt-in (`exact`), so no other program's results change; the CPU test checks each access's cycle and stalls. The IRQ model does not include the 6502's taken-branch quirk (a taken branch that stays on its page does not check for an interrupt in its last cycle, so the interrupt waits one more instruction). That affects only main's jitter, which `stable()` absorbs with margin (see the verdict), and not the `nop`s, so the tests are unaffected.
- **`inc`/`dec $D012`'s first write:** the read-modify-write writes the old value back first; each is followed by the acknowledgement, so any interrupt that write might cause is cleared. Confirmed in VICE by the example.
- **Skill page and example:** the cycle numbers match the tests (lda zp + sta abs: cycle 15; lda # + sta abs: cycle 14; on a bad return line, 57). `stable.tern`'s lines (interrupts on lines ending in 101 from 53 to 245, bars from 55) avoid bad lines with scroll 3.
- **Methods over 100 lines:** none new.

## Done when

- [x] `c64.stable()`, an `interrupt fn` part the handler calls first, the handler installed with `set_irq` after `kernal_off()` (the raster line's offset is question 214 (1)).
- [x] No `align` for code; timing independent of placement (straight-line waits, no page-crossing indexed accesses, the branch to the next instruction); a test builds it at several placements, including straddling a page, and finds the same cycle.
- [x] `C64Chips` has bad lines and the cycle within the line; a test checks that the handler's first store lands on the same cycle in every frame and on bad lines.
- [x] The skill has a page on raster timing: bad lines, the interrupt's entry jitter, writes in the side border, the routine. Finding 1 is in the library's comment, not the skill page.
- [x] `bars` is unchanged (`validation/c64/bars` is not touched).
- [x] An example in `examples/c64/` (`stable.tern`) uses the routine and is checked in VICE (`TERN_REAL` test passes).
