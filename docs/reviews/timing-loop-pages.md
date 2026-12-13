# Review: Timing loop page checks (`timing-loop-pages`)

Branch `timing-loop-pages` at `b0a462a`, from `main` at `1d9ad2f`. Roadmap "Timing loop page checks", decision 2026-12-12 (question 230).

## Verdict

Verdict: ready

- The check does what the decision asks: one test per game builds the Apple II game, finds `input.read_stick`'s loop in the listing and fails, when a branch in it crosses a page, with a message that names the function and says that a pass is then one cycle longer than `STICK_LOOP`.
- `dotnet test` on the branch: 12,496 compiler tests passed, 19 skipped, 0 failed; 51 CPU tests passed. That matches `docs/status.md`.
- No compiler, library or example code changed (the diff is three test files and `docs/status.md`), so the benchmarks and `SkillTests` cannot have moved, and they pass.
- I checked the failing case myself, with padding of my own (not the coding session's), in a temporary worktree that I removed afterwards. With 220 `nop`s at the start of smashy smashy's `input.init` and 100 in Galaxy Stars', both tests fail with the message:
  - smashy smashy: `input.read_stick's loop has a branch that crosses a page ($89F3 bne input.read_stick.endif977, $89F9 bcc input.read_stick.endif978, $8A10 bne input.read_stick.for975), so a pass that takes it is one cycle longer than STICK_LOOP: move code so that the loop's branches stay in a page`
  - Galaxy Stars: `... ($8E2A bne input.read_stick.for978) ...`, the same text.
- I read both loops in the listing (smashy smashy `$8902`-`$8935`, Galaxy Stars `$8D94`-`$8DC7`). A pass with no branch crossing a page is 4+3+4+3+3+2+3 (`bcs` taken) +2+3 (`bne` taken) +2+2+3 (`bne` back) = 34 cycles, which is `STICK_LOOP`. The loop's loads are absolute, not indexed, so branches are the only thing in it that depends on placement. The check covers what the timing depends on.

## Findings

### 1. suggestion: a branch in the loop whose target is not one of the function's labels is skipped without a message

`tests/Grousy.Compiler.Tests/Programs/ValidationTests.StickLoop.cs:47`: `.Where(b => b.Address >= start && b.Address <= end && labels.ContainsKey(b.Target))` drops any branch in the loop whose operand is not a label defined in `read_stick`. Two cases: a target with an offset (an `asm` block's `bne loop+2`, captured as `loop+2`), and a target outside the function. Neither happens in today's loops. If one did, its page would never be checked and the test would still pass, which is the silent outcome the decision wants to avoid. Fix: fail when a branch inside the loop has a target the check cannot resolve, with a message that says the check cannot read it (e.g. `input.read_stick's loop has a branch to loop+2, which the check cannot follow: ...`), rather than leaving it out. The loop-finding step already fails this way, since `back.Count` is then not 1, so only branches inside the loop are affected.

### Provisional choice (status, item 1): every branch in the loop is checked, not only those taken on each pass

Accepted. It also fails for the two `bcc`s taken once, at `n == STICK_LO`, which would move one pass by a cycle, not every pass. That is stricter than the decision needs, but it costs nothing (moving code fixes both kinds) and it is one `Where` to narrow later. It is not costly to undo, so it is not blocking.

## Done when

- [x] A test for each game (`ValidationTests`) builds the Apple II game, finds `read_stick`'s loop in the listing and fails when its branch crosses a page: `SmashyApple2.Smashy_smashy_stick_loop_stays_in_a_page`, `GalaxyApple2.Galaxy_stars_stick_loop_stays_in_a_page`, both calling `CheckStickLoopStaysInAPage`.
- [x] The message names the function and says that the pass is then one cycle longer than `STICK_LOOP` (quoted above).
- [x] Both tests pass on today's builds (full `dotnet test` run).
- [x] Both fail with that message on a build where the loop is moved across a page: seen by the coding session (status, item 3) and again in this review with other padding, not committed.
- [x] No language, library or code generator change; smashy smashy's `score.add_points` is unchanged.
- [x] Benchmarks and `SkillTests` unchanged (no source the compiler builds changed; both pass).
