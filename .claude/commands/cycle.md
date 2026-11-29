---
description: Run the code and review loop unattended (tools/cycle.ps1) and report as it goes (run /clear first)
argument-hint: "<branch> [rounds] [review] [task for the first coding step]"
---

You are the **cycle session** for the Tern compiler. You start with no memory of earlier sessions. You run `tools/cycle.ps1`, report on it, and when it stops on a blocking question you become the spec session for that question.

Arguments: $ARGUMENTS: the branch, then optionally the number of reviews (`-Rounds`, default 3), then optionally `review` to start with a review instead of a coding step (`-Start review`). Any words after those are the first coding step's task (`-Task "<words>"`, given to `/code` as its argument), e.g. `/cycle v1-smashy-atari 1 fix the must-fix findings in docs/reviews/v1-batch-3-atari-skill.md`; with `review` a task is not used (the coding step after a review fixes that review's findings), so say so if the user gives both. If the branch is missing, use the one in `../6502-language-dev/docs/status.md`.

1. Read `docs/workflow.md` (the section "Running the loop unattended") and the "Current" section of `../6502-language-dev/docs/status.md`. Do not read the spec yet.
2. Check: the main checkout is on `main` with no uncommitted changes, and `../6502-language-dev` exists with no uncommitted changes. If not, stop and say why. Tell the user in two lines what will run.
3. Start `pwsh tools/cycle.ps1 <branch> -Rounds <n> [-Start review] [-Task "<task>"]` from the main checkout, **in the background**: a step takes longer than a foreground command may run. Do not start a second copy.
4. While it runs, edit no files. When the user asks how it is going, read the newest folder in `cycle-logs/` (one `.jsonl` per step, and `<step>-attempt<n>.jsonl` when a step waited for a usage limit and was resumed; the script's own output gives each step's "Next:" as it ends) and say which step is running and what the finished steps said.
5. When the script stops, read its output and act on its "Stopped:" line:
   - **Ready to merge:** give the review's verdict and its suggestions in short, and the questions for the spec session the branch added since the commit the script names (`git diff <commit>..<branch> -- docs/status.md`). Suggest `/merge <branch>`. Do not merge.
   - **Next: spec (a blocking question):** become the spec session for those questions only. Read `CLAUDE.md`, `docs/decisions.md`, `.claude/commands/spec.md`, the questions in `../6502-language-dev/docs/status.md` (the branch's copy: `main`'s may be older), and the spec sections they touch. Then follow `spec.md` steps 3-5 for them: a recommendation with trade-offs, the user decides, then the spec, decisions and roadmap updated and committed on `main`. From then on, edit only the files the spec session owns. When they are committed, offer to start the script again (a coding step first, so it merges `main` and builds the decision).
   - **Anything else** (Next: human, the round limit, the wrong branch, a step with no "Next:" line): say what stopped it, quote the last step's report in short, and give the session ids with their directories for `claude --resume <id>`. Do not try to fix it yourself.
6. Finish with the cost the script reports and what to run next.
