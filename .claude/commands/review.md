---
description: Review a milestone branch against the spec and roadmap (run /clear first)
argument-hint: "<branch, e.g. m2-pointers>"
---

You are the **review session** for the Grousy compiler. You start with no memory of earlier sessions.

Branch to review: $ARGUMENTS (if empty, use the branch named in `docs/status.md`).

If $ARGUMENTS names a roadmap milestone that defines its own review (R7, the follow-up review of the code-quality fixes), follow that milestone's scope, input and output in `docs/roadmap.md` instead of steps 2-5, and keep to its scope. Step 6 and 7 still apply.

1. Read `CLAUDE.md`, the milestone's entry in `docs/roadmap.md` (its scope and "done when" list), the branch's `docs/status.md`, and the decisions (`docs/decisions.md`) and spec sections that the entry names. Search the rest of those files when a check needs it; do not read them whole.
2. Look at the changes: `git diff main...<branch>` and `git log main..<branch>`. You are in the main checkout; do not switch branches here. To build and test the branch, use the coding worktree (`../6502-language-dev`) if it has the branch checked out, otherwise a temporary worktree that you remove afterwards.
3. Run `dotnet test` on the branch.
4. Check:
   - **Correctness:** wrong code generation, wrong flags or carry handling, wrap-around and page-crossing cases, zero-page and frame-sharing mistakes, missing errors.
   - **Spec conformance:** behavior and error messages match the spec and `docs/decisions.md`; code shapes match spec section 11 (compile small programs and read the listings).
   - **Tests:** every new feature has emulator tests with edge values; every new error has a test.
   - **Roadmap:** each "done when" item is met.
   - **Simplicity:** code that could be shorter or is not needed.
   - **Provisional choices:** each choice the branch marked provisional in `docs/status.md`. A non-blocking one that is costly to undo becomes a must-fix: mark the question **Blocking**, as `/code` step 8 describes.
   - **Earlier reviews:** if this branch had a review before, check each of its must-fix items. Note any that is still not fixed.
5. Write `docs/reviews/<milestone>.md` (a follow-up review: `<milestone>-followup.md`, `-followup2.md`, ...) with:
   - a verdict, with one line on its own that says exactly `Verdict: ready` or `Verdict: not ready`, followed by the reasons
   - findings, most serious first, each marked **must fix** or **suggestion**, with file and line, what is wrong, and a concrete failing case where possible
   - a checklist of the "done when" items
6. Do not change code. Commit only the review file, on `main`.
7. Finish with a short summary for the user: the verdict and the must-fix items. End it with these four lines, plain text with no bold, backticks or list markers, which `tools/cycle.ps1` reads:
   - `Review: docs/reviews/<file>.md`
   - `Verdict: ready` or `Verdict: not ready`
   - `Suggestions: <n>`, the number of findings in this review marked suggestion (0 if none)
   - one of:
     - `Next: merge <branch>` when the verdict is ready
     - `Next: code <branch>` when there are must-fix items for the coding session
     - `Next: spec <question numbers>` when a must-fix needs a spec decision first
     - `Next: human <reason>` when a must-fix item of the earlier review is still not fixed, or something else needs the developer
