# Review: Release follow-up (branch `release-followup`)

Reviewed at `59686e7` (4 commits on `main` at `e9707a0`). Roadmap section "Release follow-up: the skill in the download and faster CI"; decision 2026-12-08, "after v0.1.0".

Verdict: ready

The branch does what the roadmap asks. The skill goes into each zip and the try step checks for it. The plugin is pinned to the release tag, and a test checks that the version numbers agree. Windows and macOS run a trait-filtered subset of the tests. `ValidationTests` is split into nested classes. The three build warnings are fixed. No compiler or library behaviour changes: `BenchmarkTests` and `SkillTests` pass unchanged. The rest of the "done when" list is the `workflow_dispatch` run on `main` after the merge, which only the developer can start. The suggestions below should get a `/code` round before the merge.

## Tests run

- `dotnet build --no-incremental`: 0 warnings, 0 errors.
- `dotnet test` (C64), three full runs. Run 1: 1 failed, 12,327 passed, 19 skipped (5 m 11 s wall). Runs 2 and 3: 12,328 passed, 19 skipped (4 m 38 s and 4 m 37 s). CPU tests: 51 passed each time. See suggestion 2 for the failure in run 1.
- `dotnet test tests/Grousy.Compiler.Tests --filter "EveryOs=true"`: 221 passed, 1 skipped (`PublishedBuildTests` without `GROUSY_PUBLISHED`), 7 s.
- `ValidationTests`: 101 `[Fact]`/`[Theory]` attributes on `main` and on the branch. `git diff -w` shows only the nested class headers, helpers moved from the nested classes to the outer class, `ExpectAppleWinScreenshot` taking `output`, and the `OneEmulator` lock. No test body changed.

## Findings

### 1. Suggestion: `grousy run` and `grousy bench` tests are not in the Windows/macOS subset

`tests/Grousy.Compiler.Tests/Tools/RunToolTests.cs`, `Tools/BenchToolTests.cs`

The decision says Windows and macOS run "`PublishedBuildTests`, the CLI tests, and any test of paths or files". `RunToolTests` calls `Cli.Run(["run", ..., file, ...])` on files in temporary folders (lines 159-163 and 428-440). `BenchToolTests` calls `Cli.Run` four times on temporary source files. Both test the CLI's subcommands with real paths, but neither has `[Trait("EveryOs", "true")]`. A path or quoting bug that only shows on Windows in `grousy run --dump` or `grousy bench a.grousy b.grousy` would therefore be missed. `LineTableTests` (the `.lines` file) is a smaller case of the same thing. Fix: add the trait to these classes and add them to the set that `ReleaseTests.The_workflows_tests_on_every_machine_select_the_classes_that_touch_it` checks. They are fast in-process tests, so the job's time barely changes.

### 2. Suggestion: one unexplained failure in three full runs

In the first of my three `dotnet test` runs, one compiler test failed. I had kept only the last lines of that output, so I do not know which test it was. The next two runs passed completely. The most likely cause is the known timing flake in `docs/status.md` (Known limitations): `OptimizerTests.A_long_function_is_optimized_quickly` has a 5 s limit and fails "when the whole suite runs in parallel on a loaded machine". This branch makes that load heavier, because the twelve `ValidationTests` classes now run alongside everything else. A flake now matters more than before, because the release's Linux job runs the whole suite and a failed `test` job stops the packages. Fix: run the suite a few times and record any failure. If it is that test, raise its limit, or put it in a collection with parallelization turned off, so that a release run cannot fail on machine load. Note the result in `status.md`.

### 3. Suggestion: the Linux job's time is still bounded by `SmashyApple2`

`status.md` says the longest class is now `SmashyApple2` (132 s of serial tests locally on 32 threads), then `GalaxyApple2` (73 s). The goal is under half of `v0.1.0`'s 611 s on Linux, about 305 s. GitHub's 4-core runners are slower per core than the development machine, and that one class also competes with the rest of the suite. So it may set a floor close to the goal. `status.md` already names the fallback (split these two classes by test). Splitting them now costs little and avoids a second dispatch run and a follow-up branch if the first run misses the goal. This is optional: the goal is only measurable after the merge.

## Checked, no finding

- **The skill in each zip** (`release.yml`): the publish step copies `.claude/skills/grousy` to `dist/$name/skills/grousy` (bash, so it works on the Windows runner). The try step checks `skills/grousy/SKILL.md` next to the unzipped executable. The `SKILL.md` line matches the decision: `grousy` is two folders above `skills/grousy/`, with `lib/` beside it. The repository's `dotnet run` line is kept, and the "ask the user" fallback remains for other locations. The README names the folder, explains how to add it to Claude Code, and says the plugin follows the latest release. `SkillTests` pass.
- **The plugin on the release tag:** the `marketplace.json` entry is `{ "source": "github", "repo": "revlayle/grousy", "ref": "v0.1.0" }` and `plugin.json` has `"version": "0.1.0"`. `ReleaseTests.The_build_the_plugin_and_the_marketplace_name_the_same_version` reads `Directory.Build.props`, both JSON files and `Cli.Version`, and passes. The tag `v0.1.0` exists, and the repository's root `plugin.json` at that tag is what the plugin installs.
- **The workflow's tests:** the matrix runs `ubuntu-latest` with no filter, and Windows and macOS with `--filter "EveryOs=true"`. The test step now uses `shell: bash`, so the quoted filter is passed through the same way on every OS. The test projects use VSTest (`Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio`), so the CPU project matching no tests exits 0, as `status.md` says. `ReleaseTests` checks that the filter is in the workflow and that every marked class has tests. The package jobs are unchanged apart from the skill.
- **`ValidationTests` split:** the nested classes are separate xUnit test classes and run in parallel. Static state is read-only or in a `Lazy<CompileResult>`. Each real-emulator check writes to its own `CreateTempSubdirectory`. All three emulator launchers (`RunVice`, `RunAltirra`, `RunScript`, which covers AppleWin and Mesen) take `OneEmulator`, so `GROUSY_REAL` checks still run one at a time. The coding session reports all 213 passing with `GROUSY_REAL=1`. I did not re-run that, because these are its emulator checks and the only change there is the lock.
- **The three warnings:** the `Checker.Banks.cs` local is the same expression, read once, with no behaviour change. The `AtariLibraryTests` theory drops the unused `vector` and keeps it in a comment. `PlatformFolderTests.Main` is renamed `MainText`. The build shows 0 warnings.
- **Provisional choice, question 217** (the next release's notes name `skills/grousy/`; the released `v0.1.0` notes are left alone): it is cheap to change, and leaving published notes unchanged is reasonable. Not costly to undo, so not blocking.
- **Simplicity:** the changes are small. `ReleaseTests` is 56 lines. There is no new NuGet package and no method over 100 lines.
- **Earlier reviews:** this branch had none.

## Done when

- [ ] A `workflow_dispatch` run on `main` passes. This happens after the merge, and only the developer can start it.
- [x] No build warnings (checked locally: 0). [ ] No Node.js 20 warning: the artifact actions are already at `@v7`/`@v8` on `main` (`99a519e`); confirm in the dispatch run.
- [ ] The run's zips hold `skills/grousy/`. The workflow copies the folder and the try step fails without it; confirm in the dispatch run.
- [ ] The test jobs take under half of `v0.1.0`'s 611 s and 660 s (dispatch run; see suggestion 3).
- [x] Local `dotnet test` wall time measured before and after, in the commit message (`46cf06a`) and `status.md`.
- [x] The version test passes.
