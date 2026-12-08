# Review: Release package (`release-package`)

Branch `release-package` (`8435256`, `d452fba`), from `main` at `9a481da`. Roadmap section "Release package"; decision 2026-12-08.

## Verdict

Verdict: ready

- The code part is small and right: source-generated JSON with the same output, `grousy --version` from `src/Directory.Build.props` (the tag's version in the workflow), a trimmed self-contained single file when a runtime identifier is given, a test of the trimmed build behind `GROUSY_PUBLISHED`, the workflow, the release notes and the README.
- `dotnet test` on the branch (coding worktree): 12,326 passed, 19 skipped (`GROUSY_COMPARE` and the `GROUSY_REAL` checks), 0 failed. `BenchmarkTests` and `SkillTests` pass, so bytes, cycles and the skill's outputs did not move. `GROUSY_PUBLISHED=1 dotnet test --filter PublishedBuildTests` passes.
- Checked by hand: `dotnet publish src/Grousy.Cli -c Release -r win-x64 -p:Version=0.1.0 -p:DebugType=none` gives `grousy.exe` and `lib/` only, with no trim (IL) warnings; the workflow's "Try the download" step, run as written in Git Bash against it, passes (`--version` prints `grousy 0.1.0`; smashy smashy builds for the C64, Atari, Apple II with `attract.bin`, and NES from the example's own folder; `--json` gives `"ok": true`).
- Two "done when" items cannot be checked in a review: the `workflow_dispatch` run on GitHub and the tag's draft release. Both are the developer's. Suggestion 1 says why the dispatch run has to come after the merge, not before as `docs/status.md` says. Neither one is a reason to hold the merge: the tag is pushed only after the dispatch run passes, and a failure seen only on Linux or macOS goes back to a coding session (roadmap).

## Findings

### 1. Suggestion: the workflow cannot be run by hand before it is on `main`

`docs/status.md` (Current, "Next step") tells the developer to push the branch and run the workflow by hand on `release-package` before the merge. GitHub starts a `workflow_dispatch` run only for a workflow file that is on the default branch. `.github/workflows/release.yml` is new on this branch and is not on `main`, so Actions does not show "Release" in its list, and `gh workflow run release.yml --ref release-package` fails. The order that works with the roadmap's "done when": merge, run the workflow by hand on `main` (or on the branch, once the file is on `main`), fix anything seen only on Linux or macOS on a new branch, then push the tag. Fix the next step in `docs/status.md` to say this. The merge session can do it.

### 2. Suggestion: the release notes' first commands name a `hello.grousy` the download does not have

`docs/release-notes/v0.1.0.md:33-37` (and the README's new paragraph, `README.md:48`) run `grousy --target c64 hello.grousy` right after unzipping. The zip has `grousy`, `lib/`, `README.md` and `LICENSE`, and no program. A reader who follows the lines as written gets a "file not found" error. Either show the three-line program first (as guide 1.1 does) or say "a program such as the guide's first example" and link to it.

### 3. Note (no finding): `grousy --version` with other arguments

`grousy --version --json` reports "Unknown option --version." with exit code 1, since `--version` is a command of its own only when it is the only argument (`Cli.cs:30`). The help shows it alone (`grousy --version`), so this agrees with the help. Not a finding.

## Provisional choices (question 216)

- **The workflow and release notes belong to the coding session:** the roadmap gives both to this milestone. The session table in `docs/workflow.md` is the spec session's to update. Cheap to change, so not blocking.
- **`osx-x64` on `macos-15-intel`:** that runner label exists today. If GitHub removes it, the roadmap's fallback (build on `macos-latest`, do not run) is a change to one matrix line. Not blocking.
- **The action versions** (`checkout@v5`, `setup-dotnet@v5`, `upload-artifact@v4`, `download-artifact@v4`) are current major versions. The first dispatch run will show whether they work. Not blocking.

## Other checks

- JSON: the only enum in the output records is `Severity` (`Diagnostic.Severity`). The switch from `JsonStringEnumConverter` to `JsonStringEnumConverter<Severity>` does not turn any other field into a number. The suite's JSON tests are unchanged and pass.
- `GrousyCompiler.DefaultLibraryDirectory` uses `AppContext.BaseDirectory`, which a single-file build sets to the executable's folder, so the download finds its `lib/` (seen in the hand check above, run from another folder).
- The workflow: top-level `permissions: contents: read`, and `contents: write` only in the `release` job, which runs only for a tag. The draft is made with `--draft --verify-tag`, so nothing is published. The version comes from the tag, or from `Directory.Build.props` in a run started by hand. On Linux and macOS, `zip` keeps the executable bit, and the zips hold a folder named after the zip.
- Byte order marks were added to `Cli.cs` and `JsonOutput.cs`. Six other files under `src/` already have one, so this is not a problem.
- No new NuGet packages: source-generated JSON is part of the framework.
- Methods over 100 lines: none new.

## Done when

- [ ] A `workflow_dispatch` run passes on all three machines and its zips work as in (3): the developer's, after the merge (suggestion 1). Step (3) passes for `win-x64` by hand; Linux was tried only through an LF, case-sensitive clone (status, item 6).
- [x] The suite, benchmarks and `SkillTests` are unchanged on Windows.
- [ ] The tag's run makes the draft release: the developer's, after the dispatch run.
- [x] Scope: source-generated `JsonOutput` with a test on the trimmed build; the workflow (test on three machines, four trimmed single files zipped with `lib/`, `README.md` and `LICENSE`, each tried on its own machine, a draft release on a tag only); `workflow_dispatch` without a release; `grousy --version`; release notes in `docs/release-notes/v0.1.0.md` with install and macOS quarantine steps and links to the guide.
