# Follow-up review: The schema's conditional rules (`schema-rules`)

Branch `schema-rules` at `7db08da` (`75d1bf1` merges `main` for the first review's file; `7db08da` fixes its one suggestion). First review: `docs/reviews/schema-rules.md` (ready, one suggestion, no must-fix).

Verdict: ready

The first review's one suggestion is fixed as it proposed: `Project.SchemaVersion()` and `Project.BuildName()` (`src/Grousy.Compiler/Projects/Project.cs:128-132`) end in `\z` instead of .NET's `$`, which also matched before a final `\n`. A build named `"a\n"` now gets E0792 instead of compiling and failing at the write with an OS message, and a `$schema` address ending in `\n` gets E0788. Both now agree with the schema. `ProjectSchemaTests.Rules` has the two cases (38 now), and the commit says both failed before the fix. `dotnet test` on the branch: 12,629 compiler tests passed (19 skipped) and 51 CPU tests. `BenchmarkTests` and `SkillTests` are unchanged.

## Findings

None.

## Checks made

- The compiler's project reader has no other regular expressions (`grep Regex src/Grousy.Compiler/Projects/`). The schema's other patterns map to checks without `$`: `output` (E0801) uses `IndexOfAny`/`Contains`, and the one-line check (E0807) looks for the characters. So no other pattern has the same gap.
- `\z` keeps `SchemaVersion()`'s version group: `project-(\d+)\.json\z` still captures the number for E0789's version check, and the existing `$schema` cases still pass.
- A build name ending in `\r` was already rejected, since `\r` is not in the character class.
- `docs/status.md` describes the fix (step 3, item 5) and the new test count. That matches the run.

## Earlier review

- Suggestion 1 (.NET's `$` in the build-name and `$schema` patterns): fixed in `7db08da`, with tests.

## Done when

- [x] The schema states with `if`/`then` that a build's `target` and `main` are required unless the top gives them.
- [x] A `cartridge` is required on a build whose target, its own or the top's, is `nes`.
- [x] The other rules the schema could state are listed and added, and the ones it cannot state are listed and left to the compiler.
- [x] `ProjectSchemaTests` checks, for each conditional rule, a project the schema accepts and one it rejects, and that the compiler agrees on each.
- [x] The schema rejects each case the compiler rejects for these rules, and accepts the repository's project files.
- [x] The suite passes (12,629 passed, 19 skipped; 51 CPU tests).
