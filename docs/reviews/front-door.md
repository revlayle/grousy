# Review: Front door: one options record

Branch `front-door` (3 commits from `main` at `0692799`: `bf5fed0`, `e78475c`, `683ec41`). Roadmap "Front door: one options record", decision 2026-12-13 (architecture review finding 13), under the review brief's rules 1-7 with rule 2's exception.

Verdict: ready

The diff is the signature change and its call sites, and nothing else:

- `src/`: `CompileOptions` (a public sealed record with init members) in `GrousyCompiler.cs`; `Compile(string, CompileOptions?)` and `Check(string, CompileOptions?)` replace the old optional parameters, which are gone; the driver's private `Checking` takes the record. Besides these, only the four callers in `src/` (`Cli.Commands.cs` twice, `Bench.cs`, `Server/Workspace.cs`) change, one line each.
- Tests: 60 files, 176 lines removed and 176 added. Every added line is a `GrousyCompiler.Compile`/`Check` call written with `new() { ... }`. No other line changes: no assertion, no expected value. The count of `GrousyCompiler.Compile(`/`Check(` calls in `tests/` is 316 on both sides. I spot-checked the positional calls the script had to map (`Compile(main, null, path, "lib")` becomes `SourcePath = path, LibraryDirectory = "lib"`; `Compile(source, null, path, Lib)`; `Check(..., sourcePath:, openFile:)`), and they map to the right members.
- `tests/tools/measure-speed.ps1` builds the record for its reflection call.

Checked here:

- `dotnet test` in the coding worktree at `683ec41`: 12,497 compiler tests passed (19 skipped) and 51 CPU tests, as on `main`. `BenchmarkTests` and `SkillTests` are not touched by the diff and pass.
- Rule 1: `compare-outputs.ps1` run from `main` and then from the branch with `-Against`: "Identical: 422 files" (150 builds).
- Nothing in `docs/guide/`, the skill or the README names the old signatures.

## Findings

None that must be fixed, and no suggestions.

Notes, not findings:

- **The behaviour change the status names is none in practice.** `Check` now reads `WarnLibrary` (before, it was fixed to false) and `Compile` reads `OpenFile` (before, fixed to null). Both default to the old fixed values, no caller sets either on the other method (`OpenFile` is set only by the language server's `Check` and two `CheckTests`; `WarnLibrary` only by `Compile` calls), and the comparison is identical. This is the roadmap's "members that apply to one of the two are still in the one record", and passing them through is simpler than ignoring them.
- **"The files (`SourceFiles`, finding 4)" as `OpenFile`.** The roadmap lists the files among the record's members. The record carries `OpenFile`, the function `SourceFiles` is built from, rather than `SourceFiles` itself, which is internal since finding 12. The same information reaches the driver, which still creates `SourceFiles` in one place (`Checking.Run`), and no internal type becomes public. Accepted.
- **Provisional choices** (status): the name `CompileOptions`, `options` itself optional (`Compile(source)` unchanged), and the two members read by both methods. All are cheap to change, and none needs the spec session. `CompileOptions` is a new public type. It is the front door's own parameter, which decision 2026-12-13 (question 231, "the types their public members name") covers.
- **Rule 4:** the status's figures show a loaded machine. The side-by-side measurement in one process (-5.9%, then +0.5%) is the credible one, and the change adds one record allocation per compile, so it cannot cost 5%. Within the threshold.
- The `<param name="options">` text on `Compile` and `Check` lists "the target, the paths, the limits and the warnings" but not the optimizer and the files. The record's own summary lists all six, and the param text points to it. Too small to send back.

## Done when

- [x] `Compile` and `Check` take the record and no other optional parameter (`GrousyCompiler.cs`: `Compile(string source, CompileOptions? options = null)`, `Check(string source, CompileOptions? options = null)`; old signatures removed).
- [x] Rule 1's comparison shows identical outputs (422 files, re-run in this review).
- [x] The test count is unchanged (12,497 passed, 19 skipped; 51 CPU tests).
- [x] Every assertion is unchanged (the test diff is call lines only, 176 for 176).
- [x] `BenchmarkTests` and `SkillTests` are unchanged (not in the diff; they pass).
- [x] A review confirms the diff is the signature change and its call sites only (this review).
