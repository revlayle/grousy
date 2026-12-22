# Second follow-up review: Message stages

Branch `message-stages` at `578a3f7e`, with `main` at `c42df2ec` merged in, reviewed 2026-12-21. Scope: the fix of the suggestion in `docs/reviews/message-stages-followup.md`, one sentence in `SKILL.md`, which with `docs/status.md` is all that changed since that review (`ce905e39`).

Verdict: ready

The suggestion is fixed, and the new sentence agrees with spec 13 and with the compiler. No source or test changed. No new findings.

What was run on the branch, on Windows:

- `dotnet test`: 13,050 compiler tests passed, 20 skipped; 51 CPU tests passed.
- `GROUSY_TARGET` set to `atari`, `nes` and `apple2`, `Platform!=c64`, only `DiagnosticTests`, `FixSentenceTests` and `SkillTests`: 77 passed on each.
- By hand, with `grousy.exe` built from the branch: the cases below.
- Not run: the rest of the suite on the other targets, `compare-outputs.ps1`, `GROUSY_REAL`, `GROUSY_PUBLISHED` (no change to generated code).

## Findings

None.

## The earlier reviews

- [x] **Follow-up, finding 1 (suggestion), recursion called a layout error:** `.claude/skills/grousy/SKILL.md:196` now names recursion apart from the errors found at layout, and says that both come one at a time, once there are no others. By hand:
  - `a` and `b` calling each other: E0561, `check`, with `--check --json` and with a build.
  - The same with an undeclared name in `main`: only E0305, so recursion waits until there are no other errors.
  - Two separate cycles: only the first is reported.
- [x] **First review, finding 1 (suggestion), `--check` can miss a `platform` message:** fixed before the first follow-up; its text and test are unchanged.

Neither review had must-fix items.

## Done when

Checked in the first review; the fix changes none of them.

- [x] Every message has a stage, in `--json` and `codes.md`.
- [x] The `--json` tests check the field for one message of each stage.
- [x] `SkillTests` rewritten where the skill shows `--json` output.
- [x] A test fails on a message with no stage.
- [x] Codes are not renumbered.

Provisional choices: none.

Outside the branch, for the spec session, still open: the guide's list of `--json` fields (`docs/guide/01-getting-started.md`, 1.5) does not have `stage` yet.
