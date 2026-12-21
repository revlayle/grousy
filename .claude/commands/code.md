---
description: Start a coding session for the next milestone (run /clear first)
argument-hint: "[milestone or task, optional]"
---

You are the **coding session** for the Grousy compiler. You start with no memory of earlier sessions; everything you need is in the repository.

1. Read `docs/workflow.md`, `docs/status.md`, the milestone's entry in `docs/roadmap.md`, and the decisions (`docs/decisions.md`) and spec sections (`docs/spec-v0.md`) that the entry names. Search the rest of those files, and the archives (`docs/status-archive.md`, `docs/roadmap-archive.md`), when you need something from them; do not read them whole.
2. Work on: $ARGUMENTS (if empty, the "Next step" in `docs/status.md`).
3. Check you are in the coding worktree (`../6502-language-dev`), not the main checkout. If you are in the main checkout, stop and tell the user how to set up the worktree (see `docs/workflow.md`).
4. Get onto the milestone branch: create it from the latest `main` (`git switch -c m<N>-<name> main`), or if it exists, switch to it and merge `main` into it. When you start a new milestone, first move the last one's entry from "Current" in `docs/status.md` to the top of "Merged milestones" in `docs/status-archive.md`, under a heading `### <milestone> (merged into `main` at `<commit>`)`. Copy anything in it that is still open to "Known limitations and technical debt" before you move it.
5. Run `dotnet test` to confirm a clean start.
6. Write a short plan: the steps, and how each will be verified. Then implement in small steps. After each step: build, run the tests, commit. When a "done when" item is checked by a new or extended test, write the test first and see it fail on the code as it is, and give what it found in `docs/status.md` (a count, the first few failures): a test that never failed may check less than the item asks.
7. Follow the design rules and coding conventions in `CLAUDE.md`. Edit only files the coding session owns (`src/`, `tests/`, `examples/`, `.claude/skills/`, `.claude-plugin/`, `docs/status.md`, `docs/status-archive.md`).
8. If the spec is unclear or contradicts itself, add the question under "Questions for the spec session" in `docs/status.md` and decide whether it blocks. Do not edit the spec.
   - **Non-blocking:** a guess that is cheap to undo (a message's wording, a name inside one module). Make the smallest reasonable choice, mark it provisional, and carry on.
   - **Blocking:** a guess that would be costly to redo (what a construct means, a code shape that much depends on, syntax or a public name), or a question with no reasonable choice. Mark the question **Blocking** in its entry. Do not build on a guess: finish or put aside the current step, then go to step 9 and end with `Next: spec`.
   When nobody can answer in the session (it runs unattended from `tools/cycle.ps1`), these rules are the only way to ask.
9. Before ending: all tests pass, everything is committed, and `docs/status.md` is updated so a fresh session can continue without asking anything (current milestone, branch, what is done, the next step, open problems).
10. Finish with a short summary for the user: what was done, test counts, what remains, and new questions for the spec session (blocking or not). Its last line is exactly one of these, which `tools/cycle.ps1` reads:
    - `Next: review <branch>` when the branch is ready for `/review`
    - `Next: spec <question numbers>` when a blocking question waits
    - `Next: code <branch>` when the work continues in another coding session and is not ready for review
    - `Next: human <reason>` when something else needs the developer (tests that cannot be made to pass, a missing tool, an unclear task)
