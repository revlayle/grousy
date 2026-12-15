# Follow-up review: Project files

Branch `project-files` at `b25b249` (since the first review: `606a7a5`, a merge of `main` that brings only the review file, and `b25b249`, the tests). First review: `docs/reviews/project-files.md`.

Verdict: ready

The only must-fix item from the first review is fixed. `b25b249` adds a test for each of the eleven untested errors, at its line and column and with its code. It changes no compiler code. `dotnet test` on the branch passes: 12,569 compiler tests (19 skipped) and the CPU tests. That is 11 more than at the first review, one per error. The first review found the rest of the milestone done, and this round changed nothing outside the tests and `docs/status.md`.

The first review's three suggestions (findings 2-4) are not done yet. `docs/status.md` says so and plans a coding round for them before the merge. They are repeated below so that the round has them in one place.

## Earlier review's must-fix items

- **Finding 1, eleven new errors without tests: fixed.** `tests/Grousy.Compiler.Tests/Targets/ProjectFileTests.cs:152-196`:
  - `A_value_of_the_wrong_shape_is_an_error` is a theory with seven cases: E0784, E0790, E0793, E0802, E0803, E0777 and E0782. Each case checks the message, the position and `Parts.Code`.
  - `Empty_builds_are_an_error` covers E0791.
  - `A_description_with_a_line_break_is_an_error` covers E0807 with a JSON `\n` escape, which is the case that can actually happen.
  - E0819 and E0820 are tested through `Project.ForSource`, as asked.

  The coding session ran a mutation check, changing E0791's text and code and E0819's code. Exactly the matching tests failed. The positions match the reader: column 1 for a top-level list, and the value's own column for each field.

## Findings

### 1. suggestion: a trailing comma gives System.Text.Json's own advice

This is the first review's finding 2, still open. `src/Grousy.Compiler/Projects/JsonTree.cs:73` puts the reader's exception text into the message. For a trailing comma, that text ends with "Change the reader options", advice the user cannot follow. Give the trailing comma its own message ("JSON allows no comma after the last field. Remove the comma"), or strip the reader's advice from the text. Question 232 (f) says trailing commas stay an error.

### 2. suggestion: project file paths are absolute in messages, and `src\..\grousy.json` in others

This is the first review's finding 3, still open.

- `Project.Read` (`src/Grousy.Compiler/Projects/Project.cs:69`) puts the file's full path in every error (`C:\tmp\p1\bad.json:4:58: error: ...`). The program's own errors in the same run keep the path as the user gave it (`src\err.grousy:2:3`). Keep the project file's path as given, or as `FindBuild` makes it.
- `FindBuild` (`src/Grousy.Compiler/Tools/Cli.Projects.cs:131-132`) prints `src\..\grousy.json` for `grousy src/main.grousy` when the project file is one folder up. Make the path relative to the current folder (`grousy.json`), since that is the command the user types.

### 3. suggestion: a moved memory block's region names are each reported as undeclared

This is the first review's finding 4, still open. A source with a `memory` block that declares region `bufs` gets E0821 at the block. It also gets "'bufs' is not declared" at every `@ bufs`. The parser already reads the block's region, overlay and bank names for E0821's fix. It could keep them, so that the checker skips "not declared" for those names after `@`.

## Provisional choices

No change since the first review. Questions 232 and 233 are cheap to undo, and none needs to become blocking.

## Done when

- [ ] **The `memory` block and `default target` are gone from the parser and the guide.** The parser part is done. The guide belongs to the spec session and comes after the merge (first review). This does not block the coding session.
- [x] **Every program builds from its project file with the same bytes as before.** Checked in the first review, and no compiler code has changed since.
- [x] **The suite passes on all four platforms.** C64: 12,569 passed, re-run here. The other platforms were checked in the first review, and the new tests name their target in the JSON.
- [x] **`BenchmarkTests` and `SkillTests` are unchanged except where they show a `memory` block.** Both pass, and this round left them as they were.

The roadmap's items:

- [x] The project file as spec 12.4 gives it, with the schema at `schema/project-1.json`.
- [x] The `memory` object (8.4).
- [x] The CLI.
- [x] Removed from the language, with the move-it error and its JSON fix (finding 3 is a suggestion).
- [x] The language server.
- [x] Programs: a project file per example folder and per validation program.
- [ ] The guide and the skill: the skill is done, and the guide is the spec session's.
- [x] Every new error has a test: fixed in `b25b249`.
