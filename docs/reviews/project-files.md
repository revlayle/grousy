# Review: Project files

Branch `project-files` (22 commits, `f8ec50c`..`b52d6b7`, from `main` at `7afdcf6`). Roadmap milestone "Project files"; decision 2026-12-14, "Project files"; spec 2.2, 8.4, 8.5, 12.2, 12.3, 12.4, 13.

Verdict: not ready

The milestone does what it should. The reader, the CLI, the harness, the language server and the removal of the `memory` block and `default target` all work, and the programs build from their project files with the same bytes as before. I re-ran rule 1 myself: `compare-outputs.ps1` from `main` against the branch's script. All 94 builds' binaries, label files and overlays are identical. The listings and line tables differ only in source line numbers and the padding of their columns. The rest are the expected changes: `player_api.grousy`'s comment, the NES E0729 text in six error-corpus outputs, `player_host` now building, and the plug-ins and Galaxy Stars checks as new builds. The suite passes on the C64 (12,558, 19 skipped), and I re-ran it with `GROUSY_TARGET=nes --filter "Platform!=c64"` (11,986, 15 skipped). `BenchmarkTests` is unchanged and `SkillTests` changed only where a memory block became a project.

One must-fix: eleven of the new error codes have no test, which the coding conventions require ("Every new compile error gets a test"). The rest are suggestions.

## Findings

### 1. must fix: eleven new errors have no test

The project reader's errors for a value of the wrong shape, and the harness's two errors, are never triggered by a test. I searched the tests for their codes and for their message texts.

| Code | Where | Message |
|---|---|---|
| E0784 | `src/Grousy.Compiler/Projects/Project.cs:134` | "The project file holds a list, and it must hold an object." (e.g. a file that is `[]`) |
| E0790 | `Project.cs:185` | "'builds' is a list, and it must be an object ..." |
| E0791 | `Project.cs:187` | "'builds' is empty." (`{ "builds": {} }`) |
| E0793 | `Project.cs:204` | "The build 'a' is a string, and it must be an object." |
| E0802 | `Project.cs:282` | "'cartridge' is a string, and it must be an object." |
| E0803 | `Project.cs:293` | "'options' is a string, and it must be a list ..." |
| E0807 | `Project.cs:317` | "'description' is one line, and this one has a line break." (`"description": "a\nb"`) |
| E0777 | `src/Grousy.Compiler/Projects/MemoryMap.cs:35` | "'memory' is a list, and it must be an object ..." |
| E0782 | `MemoryMap.cs:66` | "'program' is a string, and it must be a list of ranges." (`"program": "$0801..=$9FFF"`) |
| E0819 | `Project.cs:95` | the harness's build description that is not an object |
| E0820 | `Project.cs:109` | the harness's build description with a field other than `memory`/`cartridge` |

Add one test for each, at its line and column, in `ProjectFileTests` (the E0819/E0820 tests through `Project.ForSource` or `TestTarget.Build`). E0784, E0790, E0793, E0777, E0782, E0802 and E0803 fit one `[Theory]` beside `A_value_of_the_wrong_type_is_an_error`.

### 2. suggestion: a trailing comma gives System.Text.Json's own advice

`src/Grousy.Compiler/Projects/JsonTree.cs:73` puts the reader's exception text into the message. For a trailing comma, the most likely slip in a hand-edited JSONC file, that text is:

```
grousy.json:8:3: error: The project file is not valid JSON: The JSON object contains a trailing comma at the end which is not supported in this mode. Change the reader options. Check the JSON at this place: ...
```

"Change the reader options" is advice to the compiler's author, which the user cannot follow. Give the trailing comma a message of its own ("JSON allows no comma after the last field. Remove the comma"), or strip the reader's advice from the text. Question 232 (f) decides that trailing commas stay an error, and this keeps that decision.

### 3. suggestion: project file paths are absolute in messages, and `src\..\grousy.json` in others

- `Project.Read` (`Project.cs:69`) gives every error the file's full path. So `grousy bad.json` and `grousy src/main.grousy` print `C:\tmp\p1\bad.json:4:58: error: ...`, while the program's own errors in the same run print `src\err.grousy:2:3`. The status says "Paths in messages keep the form the user gave". Keep the project path as given (or as `FindBuild` makes it) in its errors, as for the source file.
- `FindBuild` (`src/Grousy.Compiler/Tools/Cli.Projects.cs:131-132`) builds the project's path from the file's folder plus a relative step up. For `grousy src/main.grousy` with `grousy.json` one folder up, that gives `src/main.grousy is the main file of 2 builds in src\..\grousy.json: c64, atari. Name one: grousy src\..\grousy.json <build>`. A path relative to the current folder (`grousy.json`) reads better and is the command to type.

### 4. suggestion: a moved memory block's region names are each reported as undeclared

```
var buf: [u8; 16] @ bufs     // with a memory block that declares region bufs
```

This gives E0821 at the block and also `9:21: 'bufs' is not declared`, once at every `@ bufs`. Spec 13 avoids follow-on errors from a broken declaration. The block's region, overlay and bank names are known when E0821 is made (`MemoryJson` reads them), so the parser could keep them, and the checker could skip "not declared" for those names after `@`. This is minor, since E0821's fix already names them.

## Provisional choices (questions 232, 233)

I checked each one: they are cheap to undo (a message, a JSON field, a check, one CLI function) and nothing outside the CLI and the tests depends on them. No question needs to become blocking.

- 233, where `grousy bench` reads the variant's build, departs from spec 12.4's "`grousy bench` ... reads no project". The departure is justified, since without it no NES file can be benched, and the change is small. The spec session should settle it, but it does not hold up the merge.
- 232 (k), the schema at `schema/project-1.json`: fine as a provisional place.

## Done when

- [ ] **The `memory` block and `default target` are gone from the parser and the guide.** The parser part is done: `Parser.Moved.cs` reads and reports each construct (E0821, E0822, with the build's JSON in the fix), and `MemoryDecl` syntax, `DefaultTarget`, `CheckDefaultTargetLines` and their errors are gone. No `.grousy` file in the repository still has either. The guide (`docs/guide/02-language.md`, `03-memory.md`, `07-atari.md`, `08-apple2.md`, `09-nes.md`) still shows `memory {` blocks. It belongs to the spec session, so this part waits for the spec session after the merge, as `docs/status.md` says. It does not block the coding session.
- [x] **Every program builds from its project file with the same bytes as before (rule 1's comparison, through the projects).** I re-ran it: the binaries are identical, and the listings and line tables differ only in line numbers and padding.
- [x] **The suite passes on all four platforms.** C64: 12,558 passed. NES, re-run here: 11,986 passed. Atari and Apple II: 11,986 passed each, from the status.
- [x] **`BenchmarkTests` and `SkillTests` are unchanged except where they show a `memory` block, rewritten as a project.** The benchmark baseline is untouched. In the skill, 21 examples gained their `grousy.json`, bytes and cycles are unchanged, and two listing excerpts' line numbers moved.

The roadmap's items:

- [x] The project file as spec 12.4 gives it: every field, comments, unknown fields as errors, `System.Text.Json` with no new package. The schema is published at `schema/project-1.json`.
- [x] The `memory` object (8.4): ranges resolved at the main file's top level, module constants included (`player_api.CODE_FIRST`), and errors at their place in the project file. I checked an undeclared name, an overlap and `..` instead of `..=`.
- [x] The CLI: `grousy grousy.json [build...]`, `--target`, a file finding its project, headings, the `--json` list, and `run`/`--check` with a project. I checked them by hand on a two-build project.
- [x] Removed from the language, with the move-it error and the JSON in its fix (finding 4 is a suggestion).
- [x] The language server: the builds in the menu, `grousy.json` watched, the project's errors in it, `@` hover, definition and completion, Go to Implementations and "Also in" (`LspServerTests.Projects.cs`, 12 tests).
- [x] Programs: a project file per example folder and per validation program, and `compare-outputs.ps1` builds through them.
- [ ] The guide and the skill: the skill is done; the guide is the spec session's (see above).
- [ ] Every new error has a test (coding conventions): finding 1.
