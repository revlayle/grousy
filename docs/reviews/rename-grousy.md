# Review: Rename to Grousy

Branch `rename-grousy` (`af1bbb5`, `a2f48c3`), from `main` at `cef58b0`.

Verdict: ready

The branch renames the coding session's files and nothing else. It changes no language behavior and no generated code. I found no must-fix items and no suggestions.

- `dotnet test` on the branch (C64, in `../6502-language-dev`): 12,325 compiler tests passed and 18 skipped (`GROUSY_COMPARE` and the `GROUSY_REAL` checks), the same counts as before the rename. The CPU tests passed, and the run exited with code 0. `BenchmarkTests` and `ExampleBuildTests` are part of that run.
- `tests/benchmarks/baseline.txt` changes only in its comment (`GROUSY_UPDATE_BENCHMARKS`). No byte or cycle count moved.
- The other changed expected files change only in their `GROUSY_UPDATE_VALIDATION` comment line, apart from the title rows in bars, rainbow and picture (`TERN ON THE APPLE II` → `GROUSY ON THE APPLE II`) and their three PNG shots. Those programs print the name, so the change is expected, and status.md records it.
- `git grep -i -w tern` outside `docs/decisions.md` and `docs/reviews/` finds the name only in the spec session's files (`CLAUDE.md`, `docs/` other than `status.md`, `.claude/commands/`, `.gitignore`), in status.md's history, and in README's two deliberate mentions of the old name ("It was called Tern while it was built", "called Tern until 2026-12-08"). The roadmap gives those files to the spec session after the merge, and question 215 lists them. `tools/` has no "tern" left except inside `Pattern`.
- `grousy` is the CLI's assembly name. Help prints `grousy --target <machine> [options] <file.grousy>`. `import a` looks only for `a.grousy`, and the error names `a.grousy`. An interface module is written as `<name>_api.grousy`. The skill (`name: grousy`, `.claude/skills/grousy/`) and the plug-in (`plugin.json`, `marketplace.json`) both use the new name.

## Findings

None.

Notes, not findings:

- `.gitignore` still ignores `examples/c64/player_api.tern` and `plugins/*_api.tern`. The `_api.grousy` files that building those examples writes will show as untracked until the spec session renames the patterns. `.gitignore` is the spec session's file (workflow.md), and question 215 names it, so it is not this branch's to fix.
- The CLI compiles a main file with any extension (`a.tern`, `a.txt`), as it did before the branch. "A `.tern` file is not accepted" holds in the sense the roadmap means: no `.tern` lookup and no compatibility path. Imports find only `.grousy`.

## Done when

- [x] No "Tern" or `tern` left outside the history, except on purpose: met in the coding session's files. The spec session's files follow after the merge (roadmap; question 215).
- [x] The suite passes on every platform: C64 run here. Atari, Apple II and NES (`GROUSY_TARGET`, `Platform!=c64`, 11,754 passed each) are reported in status.md. I did not rerun them; the branch changes no code paths that depend on the platform.
- [x] Real-emulator checks pass: reported in status.md with `GROUSY_REAL=1`, after the three title shots were rewritten. I did not rerun them.
- [x] Benchmarks unchanged in bytes and cycles: the baseline diff is the comment line only.
- [x] `SkillTests` passes after its rewrite: passes. Per status.md, the diff is the rename plus two-character-wider columns from the longer file names.
- [x] Every example builds for its platforms: `ExampleBuildTests` passes.
