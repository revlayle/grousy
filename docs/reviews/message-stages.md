# Review: Message stages

Branch `message-stages` at `db259c65`, from `main` at `165ad591` with `9c524d72` merged in, reviewed 2026-12-21. Scope: roadmap "Message stages"; decisions 2026-12-20, "message stages", and 2026-12-21, question 252; spec 13 ("Messages in parts").

Verdict: ready

All 949 codes have a stage, `--json` gives it as the last field, `codes.md` has the column, and a test fails on a message without one. The table agrees with where the source raises each message. There is one suggestion, a sentence in the skill that says too little.

What was run on the branch, on Windows:

- `dotnet test`: 13,049 compiler tests passed, 20 skipped; 51 CPU tests passed.
- `GROUSY_TARGET` set to `atari` and `nes`, `Platform!=c64`, only `DiagnosticTests`, `FixSentenceTests` and `SkillTests`: 76 passed on each.
- By hand, with `grousy.exe` built from the branch: the cases below.
- Not run: the rest of the suite on the other targets, `compare-outputs.ps1`, `GROUSY_REAL`, `GROUSY_PUBLISHED` (no change to generated code).

## Findings

1. **Suggestion: the skill does not say that `--check` can miss a `platform` message.** `codes.md` (its text is in `tests/Grousy.Compiler.Tests/Compiler/FixSentenceTests.cs:139`) says that `--check` "does not report messages of `layout` and `write`", and `.claude/skills/grousy/SKILL.md:202` says it of `layout` only. But a `platform` message is found before or after the checks (spec 13), and E0719 and E0925 come from `Output/CartridgeBuild.cs`, after them. Failing case: an `nrom` build with `data nmi_vector: u16 @ $FFFA = addr(f)`, where `f` is a plain `fn`. `grousy --check --json` gives `"ok": true` and no diagnostics; the build gives E0719, `platform`. An agent that reads the skill would take a clean `--check` to mean that no `platform` message is left. Say in `codes.md` that some `platform` messages are also found only by a build, and name `write` and `platform` beside `layout` in `SKILL.md`.

## Checked

- **The table against the source:** each code's stage was listed with the file that raises it. The lexer and parser give only `syntax`; the interpreter only `compile-time`; the allocator, assembler and code generator only `layout`; `ProDosSystem.cs` only `write`; `Tools/` only `command`; `platform.json`, label formats and the plug-in loader only `project`. The files with two stages (`Checker*.cs`, `MemoryLayout.cs`, `Module.cs`, `Project.cs`, `CartridgeBuild.cs`) were read message by message, by their text in `codes.md`: the `platform` ones there are rules of a machine or a board.
- **No message without a code:** `MessageStages.Of` throws on an unknown code, and `Diagnostic.Code` starts as `""`. The two places that make a `Diagnostic` both set the code from a `Message`, and a plug-in cannot give a code of its own (a device's error becomes E0734), so this cannot be reached.
- **The table's mistakes:** a code in two stages fails when the table is built (`ToDictionary`), and a code that the compiler does not use fails the test.
- **By hand, `--json`:** an unknown option and a missing file, also with `grousy run` (`command`), an unknown board, a missing board option and two options of one group (`platform`).

## Done when

- [x] Every message has a stage, in `--json` and `codes.md`.
- [x] The `--json` tests check the field for one message of each stage: `The_json_gives_the_stage_that_finds_the_message` and `The_json_gives_the_stage_of_a_message_that_is_not_about_the_program` cover all eight, each also with `--check`.
- [x] `SkillTests` rewritten where the skill shows `--json` output.
- [x] A test fails on a message with no stage (`FixSentenceTests.Every_message_has_a_stage`).
- [x] Codes are not renumbered.

Provisional choices: none left; question 252 is settled and built as decided. No earlier review of this branch.

Outside the branch, for the spec session: the guide's list of `--json` fields (`docs/guide/01-getting-started.md`, 1.5) does not have `stage` yet.
