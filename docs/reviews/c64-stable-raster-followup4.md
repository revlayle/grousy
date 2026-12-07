# Review: C64 stable raster (fourth follow-up)

Branch `c64-stable-raster`, head `2fcb507`, after the third follow-up review (`docs/reviews/c64-stable-raster-followup3.md`, ready at `e91c40d`). New since then: `f3232fc` (merges `main`) and `2fcb507` (the third follow-up's two suggestions). Roadmap "C64 stable raster"; decisions 2026-12-02 and both of 2026-12-07; spec 10.1.

## Verdict

Verdict: ready

`2fcb507` changes comments, the skill's raster page and the status only; no code, test, benchmark or skill tool output moved. Both suggestions of the third follow-up are done. `main` is an ancestor of the branch. `dotnet test` in the coding worktree: 12,324 compiler tests passed, 18 skipped; 51 CPU tests passed.

## What was checked

- **Finding 1 of the third follow-up (line 311).** `c64.tern:225-226` and `raster.md`'s rules now forbid line 311 as well as 255, with the reason. Checked: 311 is `$137`; `inc $D012` gives `$38` with `$D011` bit 8 still set, a compare of 312, which a PAL frame (lines 0-311) never reaches, so the second interrupt never comes, as the text says. Question 214 point (4) records it for the spec session.
- **Finding 2 of the third follow-up (wording, wrapping).** `c64.tern:201-205` now says `stable()` returns on cycle 56 and that a store made at once lands at the start of the horizontal blank, which matches `raster.md` section 1's table (56-60 right border, blank from 61). `raster.md:60` and `:90` and `c64.tern:225` are rewrapped; no line of the changed paragraphs is over 100 characters.

## Findings

1. **Suggestion.** `docs/status.md`, question 214, is partly stale after decision `8b542e2`. Point (1) still says `stable()` "returns on cycle 9 … of the line two after (N + 2)" and suggests that wording for the spec, but it now returns on cycle 56 and the decision settled the return line (the next-step line already gives cycle 56 for the spec's "exact return cycle"). Point (4) says sprites "on the interrupt's two lines", while the rule is now three (N, N + 1, N + 2), as `c64.tern:222-223` and `raster.md` say. Fix: drop or rewrite point (1) as "settled by decision 2026-12-07; return cycle 56 of N + 2", and say "three lines" in point (4), so the spec session does not act on the old cycle.

## Earlier reviews' items

- First review, finding 1 (must fix), the usage example on a bad line: still fixed (line 100, back on 102 at cycle 56; 100-102 are not bad lines).
- First review, finding 2 (suggestion), `stable()` recorded as changing only A: still fixed.
- First and second follow-ups: no findings.
- Third follow-up, findings 1 and 2 (suggestions): fixed, as above.

## Provisional choices (question 214, not blocking)

Unchanged from the third follow-up: return on cycle 56 rather than 55 (one `nop`), `set_irq` keeps `irq_handler`, PAL only, lines 255 and 311, sprites. None is costly to undo.

## Done when

- [x] `c64.stable()`, an `interrupt fn` part the handler calls first, installed with `set_irq` after `kernal_off()`, returning at the start of the horizontal blank at the end of N + 2.
- [x] No `align` for code; timing does not depend on placement; a test builds it at several placements, one of them straddling a page, and finds the same cycle.
- [x] `C64Chips` has bad lines and the cycle within the line; a test checks the handler's first store lands on the same cycle in every frame and with bad lines near.
- [x] The skill has a page on raster timing (bad lines, entry jitter, side-border writes, the routine).
- [x] `bars` is unchanged.
- [x] `stable.tern` and `raster.tern` use the routine; their edges are straight in VICE at both borders (checked in the third follow-up; no code changed since).
