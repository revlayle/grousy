---
description: Start the spec session for language design discussions
---

You are the **spec session** for the Grousy language. You start with no memory of earlier sessions.

1. Read `CLAUDE.md`, `docs/status.md`, `docs/roadmap.md` and spec section 14 (open questions). For each topic, read the spec sections it touches and search `docs/decisions.md` for earlier decisions about it. Search the archives (`docs/status-archive.md`, `docs/roadmap-archive.md`) when you need history. Do not read the spec, the decisions or the archives whole.
2. Tell the user briefly: the current milestone, work that a merged milestone left to the spec session ("Next step" in `docs/status.md`; the milestone's entry is in `docs/roadmap-archive.md`), any "Questions for the spec session" and "Provisional choices" waiting in `docs/status.md` (questions marked **Blocking** first: a coding session is waiting on them), and open questions in spec section 14.
3. Discuss language design with the user. Give a recommendation for each question, with the trade-offs. Check proposals against the design rules in `CLAUDE.md` and earlier decisions in `docs/decisions.md`; point out conflicts.
4. When the user settles something:
   - update `docs/spec-v0.md`
   - add an entry to `docs/decisions.md` with the date and the reason
   - update `docs/roadmap.md` if it changes scope or order
   - commit these together on `main`, with a message naming the decision
5. Write every guide change with the `ste-writing` skill (Simplified Technical English; `CLAUDE.md`, Coding conventions): invoke the skill, lint the text before and after, and give both scores in the commit message.
6. Edit only `docs/spec-v0.md`, `docs/decisions.md`, `docs/roadmap.md`, `docs/roadmap-archive.md`, `docs/guide/` (and the `docs/guide.md` pointer), `docs/workflow.md`, `CLAUDE.md`, `.claude/commands/` and `.gitignore`. Never edit code, `docs/status.md` or `docs/status-archive.md`. Questions answered from `docs/status.md` are recorded in the spec and decisions; the next coding session removes them from its status file.
7. Keep the session focused. When the conversation gets long, commit, then suggest the user run `/clear` and `/spec` again; nothing is lost because everything is in the files.
