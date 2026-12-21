# Development workflow

Work happens in three kinds of sessions, each in its own terminal. They communicate through files in the repository, not through conversation history, so any session can be closed and restarted.

| Session | Started with | Works on | Edits |
|---|---|---|---|
| **Spec** | `/spec` | Language design discussions with you | `docs/spec-v0.md`, `docs/decisions.md`, `docs/roadmap.md`, `docs/roadmap-archive.md`, `docs/guide/` (and the `docs/guide.md` pointer), `docs/workflow.md`, `CLAUDE.md`, `.claude/commands/`, `tools/`, `.gitignore` |
| **Coding** | `/code` | One milestone (or part of one) per session | `src/`, `tests/`, `examples/`, `validation/`, `schema/`, `editors/`, `.claude/skills/`, `.claude-plugin/`, `.github/`, `docs/release-notes/`, `docs/status.md`, `docs/status-archive.md` |
| **Review** | `/review` | Reviewing a milestone branch | `docs/reviews/` |
| **Merge** | `/merge` | Merging a branch whose review is clean | the milestone's entry, from `docs/roadmap.md` to `docs/roadmap-archive.md` (and creates the merge commit on `main`) |
| **Cycle** | `/cycle` | Running the code and review loop unattended (below) | nothing; the spec session's files once it answers a blocking question |

**Starting a session:** run `/clear` (or start a new `claude`), then the command. The commands cannot clear the session themselves. Clear whenever a session gets long: everything that matters is in the files, so nothing is lost.

A session never edits files owned by another. If a coding session finds a gap or a contradiction in the spec, it writes it under "Questions for the spec session" in `docs/status.md` and makes the smallest reasonable choice, marked as provisional. The spec session resolves it later.

## Git setup

The spec and review sessions use the main checkout. Coding happens in a separate checkout (a git worktree), so switching branches there never changes the files the other sessions are looking at.

One-time setup, from the main checkout:

```
git worktree add ../6502-language-dev main --detach
```

Start the coding terminal in `C:\game-dev\6502-language-dev`.

## The cycle for one milestone

1. **Spec session** makes sure the milestone's spec sections are settled, and commits on `main`.
2. **Coding session** (in the worktree):
   - creates the milestone branch from the latest `main`: `git switch -c m2-pointers main`
   - plans, implements and tests in small steps, committing as it goes
   - updates `docs/status.md` with what was done, what is left, and anything the next session needs to know
   - a large milestone can take several coding sessions; each one picks up from `docs/status.md`
3. **Review session** (main checkout) reviews the branch against the spec and the roadmap's "done when" list, runs the tests, and writes `docs/reviews/m2.md`.
4. **Coding session** fixes the findings marked "must fix" and notes the fixes in the review file's checklist (by commit message; it does not edit the review file).
5. **Merge session**: when the review is clean, run `/merge m2-pointers` in the main checkout. It checks the review verdict and the tests, merges, tests the result, and moves the milestone's roadmap entry to the archive. Alternatively, merge by hand:
   ```
   git merge --no-ff m2-pointers
   ```
   Then the coding worktree starts the next milestone from the new `main`.

If `main` gets new spec commits while a milestone is in progress, the coding session merges `main` into its branch at the start of its next session.

## Questions from a coding session

A coding session that finds a gap in the spec adds the question under "Questions for the spec session" in `docs/status.md` and decides whether it blocks (`/code` step 8):

- **Non-blocking:** the guess is cheap to undo. The session makes the smallest reasonable choice, marks it provisional and carries on. The spec session settles it later; the review checks that the choice really is cheap to undo.
- **Blocking:** the guess would be costly to redo. The question is marked **Blocking**, the session commits what it has and ends with `Next: spec`. The spec session settles it, and the next coding session builds the decision.

## Session endings

Each `/code` and `/review` session ends its report with a `Next:` line, and a review also with `Review: <file>`, `Verdict: ready` or `Verdict: not ready` (the review file has the verdict line too), and `Suggestions: <n>`. The lines are the same whether you run the sessions yourself or the loop below does:

| Line | Means |
|---|---|
| `Next: review <branch>` | the branch is ready for `/review` |
| `Next: code <branch>` | more coding: must-fix findings, or work that is not ready for review |
| `Next: merge <branch>` | the review is clean: `/merge` |
| `Next: spec <questions>` | a blocking question waits for the spec session |
| `Next: human <reason>` | something else needs you (a finding that came back unfixed, tests that cannot pass) |

## Running the loop unattended

`tools/cycle.ps1 <branch>` runs the cycle's middle part for you: `/code` in the coding worktree, then `/review` in the main checkout, again and again, each step a new headless Claude session (`claude -p`, the same as `/clear` and the command). It stops on anything but `Next: review` after coding or `Next: code` after a review: when the branch is ready to merge, on a blocking question, on `Next: human`, when the worktree is on another branch, or after `-Rounds` reviews (default 3). It never merges. When a review is ready but has suggestions, it runs one more round first: `/code` fixes the suggestions and `/review` checks the changes. That round runs once per loop and does not count against `-Rounds`; after it, a ready review stops the loop even with new suggestions.

```
pwsh tools/cycle.ps1 v1-smashy-atari -Rounds 1            # code, then review
pwsh tools/cycle.ps1 v1-smashy-atari -Start review        # review first
pwsh tools/cycle.ps1 v1-smashy-atari -Task "the skill's Atari pages"
pwsh tools/cycle.ps1 v1-apple2 -Task "V1 batch 4"          # a new milestone: the first /code creates the branch
```

- **Permissions:** the steps run in `auto` permission mode, and anything that would need a prompt is denied instead (`--permission-prompts none`). A step that fails on a denial shows it in its log.
- **Usage limits:** a step stopped by a usage limit (the CLI's `rate_limit_event` with status `rejected`) waits: the script resumes its session every `-PollMinutes` (default 30) until it gets through, for at most `-WaitHours` (default 12), then stops with `Next: human`. Keep the machine from sleeping during long runs. A `/cycle` session shares the same limit, so it cannot report until the limit resets; the script carries on without it.
- **Cost:** `-BudgetUsd` caps each run of a step (default 25). The script prints each step's cost and the total.
- **Logs:** `cycle-logs/<time>-<branch>/`, one `.jsonl` per step; follow one with `Get-Content -Wait`. The script ends with each step's session id: `claude --resume <id>`, run in that step's directory, opens it with its whole context.
- **From a Claude session:** `/cycle <branch>` starts the script in the background, reports each step, and when the script stops on a blocking question becomes the spec session for it, so you can answer on the spot and start the loop again. With no branch, it uses the one in `docs/status.md`; when that one is already merged, it reads the roadmap for the next milestone, names its branch and task, and asks you before starting it. From a terminal, run the script directly; that suits long unattended runs, since nothing depends on a session staying open.

The loop is an addition: the manual cycle above stays the reference, and you can switch between the two at any step, since every handoff is in the files. Never run a manual session and the loop on the same branch at the same time.

## Releases

Before each minor release (`0.x.0`; not a patch release), a coding session refreshes the benchmark comparison: it updates 64tass, Prog8, cc65 and llvm-mos to their latest versions, runs `GROUSY_COMPARE=1 dotnet test`, and commits the new `tests/benchmarks/comparison.md` (decision 2026-12-17). A change in the other compilers' numbers fails nothing; the report is a dated snapshot.

## Current files and archives

`docs/status.md` and `docs/roadmap.md` hold only what is current, so a session can read them whole. History is in `docs/status-archive.md` and `docs/roadmap-archive.md`, which sessions search and do not read whole. Text is moved, not rewritten.

- **Status:** when a coding session starts a new milestone, it moves the last one's entry to the top of the archive. Anything still open goes to "Known limitations and technical debt" first.
- **Roadmap:** `/merge` moves a milestone's entry to the end of the archive when the tests pass on `main`. Work that is left to the spec session (such as the guide) stays under "Next step" in `docs/status.md`.
- **Spec and decisions** are not split, since all of their text still applies. Sessions read the sections and decisions that their milestone names, and search for the rest.

## Session handoff rules

- Each coding session ends with: tests passing, work committed, `docs/status.md` updated. No uncommitted work is left behind.
- `docs/status.md` must let a fresh session continue without asking you anything: current milestone, next step, open problems.
- The spec session records every decision in `docs/decisions.md` with the date and the reason, and updates the spec and roadmap in the same commit.
