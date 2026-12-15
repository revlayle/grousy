# Review: Build folders and project defaults (`build-folders`)

Branch `build-folders` at `12e4f64`, from `main` at `2abe51e`. Roadmap "Build folders and project defaults"; decision 2026-12-15, "project files: a folder per build, and defaults for the builds"; spec 12.3 (the interface module), 12.4.

## Verdict

Verdict: ready

- The reader applies `target`, `main` and `output` from the top to every build that does not give its own, wherever `builds` is in the file; `warnings` keeps working as before. An error in a top-level value is reported once at its place, and the builds that would use it add no E0796/E0797 of their own. I checked a few cases by hand: a top `target` with a build that gives a bad `target` of its own, a missing `main`, and a top `output` of `x/y`. Each gave the expected error and wrote nothing.
- Each build writes into `build/<build name>/` in the project file's folder, and the CLI creates the folder. Overlays go there too. The interface module stays next to its main file, and E0824 is reported before anything is written. A file with no project, and `-o`, write as before.
- The schema, the examples' and validation programs' project files, the READMEs, `compare-outputs.ps1` and the skill all follow. The language server's hover on a build shows its values with the defaults applied.
- `dotnet test` on the branch, in `../6502-language-dev`: 12,588 compiler tests passed (19 skipped), CPU tests passed, exit code 0. The working tree is clean afterwards: no `build/` folder is left in the repository. The coding session reports the other three platforms at 12,016 each. `BenchmarkTests` is unchanged. In `SkillTests`, only the two `Wrote` lines and `codes.md` changed.
- I found no must-fix items. There is one suggestion, and one note for the spec session.

## Findings

### 1. Suggestion: builds whose names differ only in case share a folder on Windows and macOS

`src/Grousy.Compiler/Projects/Project.cs:267` (`Folder = Path.Combine(_folder, BuildFolder, name)`), with the removal of `CheckOutputs` (E0809).

The decision says "Build names are unique, so no two builds can write the same file". JSON keys are unique case-sensitively, and `JsonTree` (E0773) compares them with `==`. On a case-insensitive file system, though, `c64` and `C64` are one folder. The E0809 check that went compared `OutputBase` with `OrdinalIgnoreCase`, so it caught this case before.

A failing case, run with the branch's `grousy.exe` on Windows:

```json
{ "main": "main.grousy", "builds": { "c64": { "target": "c64" }, "C64": { "target": "atari" } } }
```

`grousy grousy.json` prints `Wrote build\c64\main.prg` and then `Wrote build\C64\main.xex`, with no error. Both builds write into the one folder `build/c64/`. The Atari build's `main.lst` and `main.lines` silently overwrite the C64 build's. If both builds had the same target, the program file itself would be overwritten.

The cheapest fix is an error in the reader for two build names that differ only in case ("The builds 'c64' and 'C64' differ only in case, and would share one folder on Windows and macOS. Rename one of them"), with a test. This adds an error, so the coding session may want to raise it as a question rather than add it on its own. It is unlikely in real projects, so it does not block.

### Note for the spec session (not a coding finding): `.gitignore`

The roadmap asks for one line, `build/`, in `.gitignore`. `docs/workflow.md` gives `.gitignore` to the spec session, so the coding session left it out and listed it as question 234 (a). It still needs adding. Until it is, a build in the repository leaves untracked `build/` folders under `examples/` and `validation/`. Once `build/` is in, the old per-file lines (`examples/c64/*.prg`, ...) are only needed for files built without a project.

### The provisional choices (question 234)

- (a) `.gitignore`: see the note above.
- (b) E0824 is reported at the build being compiled, and names the first two builds of that main file. Building the whole project therefore reports it once for each such build (the test expects both). This is clear enough, and cheap to change.
- (c) Relative or absolute paths in the CLI's output, following the path of the source: consistent with how main files were shown before.
- (d) The hover reads the project as saved on disk, and does not say where each value came from. The server keeps `grousy.json` as an open document, but `Changed` skips it, and `MainsIn` filters open documents by `IsMain`, so it is never checked as Grousy source. Not closing its errors on `didClose` is right, since they came from the watcher. This is fine.
- (e) Galaxy Stars' check builds give their own `output`: fine.
- (f) The schema drops `required` on a build: right, since a JSON Schema cannot say "here or at the top".

All of these are cheap to undo, and none needs to block.

## Roadmap checklist ("done when")

- [x] **Every program builds from its project file with the same bytes as before** (rule 1, outputs compared by build). `compare-outputs.ps1` now files outputs by project folder and build name, and takes `-Repo`. The coding session ran it on `main` at `2abe51e` and on the branch: 94 builds, 385 files, identical. I did not repeat the comparison. `BenchmarkTests` being unchanged agrees with it.
- [x] **Each new error has a test.** E0824 has `ProjectCliTests.Two_builds_that_would_write_the_same_interface_module_are_an_error`, which also checks that nothing is written. E0796/E0797's new text, E0785's field list, and the top-level E0794, E0799 and output errors are tested at their place in `ProjectFileTests`. E0809 is gone, with its test turned into a test of separate folders.
- [x] **The suite passes on all four platforms.** C64 checked here. Atari, Apple II and NES are reported by the coding session (12,016 each).
- [x] **`BenchmarkTests` unchanged.**
- [x] **`SkillTests` unchanged except where the skill shows a project file or an output path.** Only the `Wrote` lines (`build/game/game.system`, `build/game/game.nes`) and `codes.md` changed.
- [x] **Build folders.** `build/<name>/` is created when missing. The interface module is written next to its main file, and E0824 covers two builds writing it. A file without a project writes next to itself. `--json`'s `files` and the CLI's output name the new paths (tested).
- [x] **Defaults:** `target`, `main`, `output` and `warnings` at the top, overridden by a build's own (`variants` waits for P1). A build with neither its own value nor the top's gives the error at the build. The schema has the top-level fields. Hover shows a build's values with the defaults applied. A file that is a main file through the default is found as one by the CLI, `grousy bench` and the language server (each tested).
- [x] **Programs:** single-machine example folders give `target` at the top. The games and validation programs give `main` and `output` at the top (`smashy`, `galaxy`, ...). The READMEs and `compare-outputs.ps1` follow. The `.gitignore` line is the spec session's (see the note).
- [x] **The skill** shows the defaults (`SKILL.md`'s command table, and `nes.md`'s bench project) and the build folder where it names an output file.
