# Follow-up review: Message stages

Branch `message-stages` at `ce905e39`, with `main` at `123344da` merged in, reviewed 2026-12-21. Scope: the fix of the suggestion in `docs/reviews/message-stages.md`, which is all that changed since that review (`db259c65`).

Verdict: ready

The suggestion is fixed, in both files and with a test. No compiler source changed. There is one new suggestion, a word in the skill.

What was run on the branch, on Windows:

- `dotnet test`: 13,050 compiler tests passed, 20 skipped; 51 CPU tests passed.
- `GROUSY_TARGET` set to `atari`, `nes` and `apple2`, `Platform!=c64`, only `DiagnosticTests`, `FixSentenceTests` and `SkillTests`: 77 passed on each.
- By hand, with `grousy.exe` built from the branch: the cases below.
- Not run: the rest of the suite on the other targets, `compare-outputs.ps1`, `GROUSY_REAL`, `GROUSY_PUBLISHED` (no change to generated code).

## Findings

1. **Suggestion: the skill calls recursion a layout error, but its stage is `check`.** `.claude/skills/grousy/SKILL.md:196` says "Errors found when the program is laid out (zero page full, recursion, an overlap) come one at a time". The sentence is older than the branch, but the same paragraph now says that `--check` does not find `layout` messages, so together they say that `--check` misses recursion. It does not: `fn a() { b() }`, `fn b() { a() }`, `fn main() { a() }` with `--check --json` gives E0561, `check`, as `codes.md` says. Take "recursion" out of the list.

## The earlier review

- [x] **Finding 1 (suggestion), `--check` can miss a `platform` message:** `codes.md` (from `FixSentenceTests.cs`) and `SKILL.md:204` now say that `--check` misses `layout` and `write` messages and some `platform` ones, which agrees with spec 13. By hand, the `nrom` build with `data nmi_vector: u16 @ $FFFA = addr(f)` and a plain `fn f`: `--check --json` gives `"ok": true` and no diagnostics, the build gives E0719, `platform`. `DiagnosticTests.Check_does_not_find_a_platform_message_that_comes_after_the_checks` checks both.

It had no must-fix items.

## Done when

Checked in the first review; the fix changes none of them.

- [x] Every message has a stage, in `--json` and `codes.md`.
- [x] The `--json` tests check the field for one message of each stage.
- [x] `SkillTests` rewritten where the skill shows `--json` output.
- [x] A test fails on a message with no stage.
- [x] Codes are not renumbered.

Provisional choices: none.

Outside the branch, for the spec session, still open: the guide's list of `--json` fields (`docs/guide/01-getting-started.md`, 1.5) does not have `stage` yet.
