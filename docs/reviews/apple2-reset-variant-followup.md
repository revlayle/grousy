# Review: The Apple II's reset as a variant, follow-up (`apple2-reset-variant`)

Branch `apple2-reset-variant` at `cc4625e3`. The first review (`apple2-reset-variant.md`) was of `39113927`: ready, one suggestion.

Verdict: ready

The suggestion is fixed, and nothing else changed but `docs/status.md` and the merge of `main`, which brought only the first review's file.

`dotnet test` on the branch (Debug): 14,615 compiler tests passed, 20 skipped, none failed; 51 CPU tests passed. The branch merges into `main` without conflicts.

Not repeated, since no code changed: the listings and byte counts, the run with `GROUSY_TARGET=apple2`, the Release run, the `GROUSY_REAL` checks and the reset by hand in AppleWin.

## Findings

None.

## The first review's findings

- [x] **1 (suggestion), the skill's sentence about shifting through tables:** `.claude/skills/grousy/apple2.md:601` says "about 18% more time". The table and the bench output above it have 1,392 and 1,180 cycles: 18.0%. The rest of the sentence agrees with the table too (16 bytes an image instead of 336; with 2,048 bytes of tables, less memory from the 7th image on). No other text in `apple2.md` still quotes the cycle counts that this branch moved.

The first review had no must-fix items.

## Provisional choices

Question 264 (a) to (c) has not changed since the first review: none is costly to undo, so none is blocking.

## Done when

Every item was met in the first review, and the change since then affects none of them.
