# Second follow-up review: Project files

Branch `project-files` at `4fa69cd`. Since the follow-up review there are two commits: `a912049`, a merge of `main` that brings only the review file, and `4fa69cd`, the follow-up review's three suggestions. Earlier reviews: `docs/reviews/project-files.md` and `docs/reviews/project-files-followup.md`.

Verdict: ready

The three suggestions are done, each with tests. The change is small: about 30 lines of compiler code. `dotnet test` on the branch passes, exit code 0. That is 12,576 compiler tests (19 skipped), 7 more than at the follow-up review, plus the CPU tests. No must-fix items were open, and this round adds none.

## Earlier review's findings

- **Finding 1, a trailing comma gets System.Text.Json's advice: fixed.** `src/Grousy.Compiler/Projects/JsonTree.cs:73-80` gives E0823, "The project file has a comma after its last field or item, and JSON allows none there. Remove the comma". The reader reports the closing bracket, so the code steps back over white space to the comma and reports the comma. When the reader gives line 1, byte 0, `comma` is -1. The `comma >= 0` guard stops that from indexing out of range. The new code has a test with two cases, an object and a list, that check the line, the column and the code. `codes.md` has the new line.
- **Finding 2, absolute and `src\..\` paths: fixed.**
  - `Project.Read` now shows the path as the user gave it. The full path is still used for `Project.Path` and to find the main files (`Project.cs:69-78`).
  - `FindBuild` uses `Path.GetRelativePath(Environment.CurrentDirectory, full)` (`Cli.Projects.cs:130`).
  - The language server and `BenchBuild` call `Read` with the full path from `Project.Find`, so they behave as before.
  - Three tests cover this: the reader, the CLI with a relative source, and the CLI with a relative project file.
- **Finding 3, region names reported as undeclared: fixed.** `Parser.Moved.cs:47-48` adds each `kind name` line's name to the file's `BrokenNames`. The checker turns those names into `ErrorSymbol`s, the same way it handles broken imports. A real declaration with the same name replaces the `ErrorSymbol` without a "declared twice" error (`Checker.Declarations.cs:49`). Two tests cover this, including a guard test that a misspelled name still gets E0305.

## Findings

None. Two small limits, which do not need another round:

- A comment between the trailing comma and the bracket (`"main": "a.grousy", // x` then `}`) stops the step back at the comment. E0823 then points at the bracket, but its text is still correct.
- The broken names are added only to the module that has the block. If another module of the same program writes `@ bufs`, it still gets "not declared". The program fails with E0821 anyway.

## Provisional choices

No change. Questions 232 and 233 are cheap to undo, and none needs to become blocking.

## Done when

- [ ] **The `memory` block and `default target` are gone from the parser and the guide.** The parser part is done. The guide belongs to the spec session and comes after the merge. It does not block the merge.
- [x] **Every program builds from its project file with the same bytes as before.** This round's code changes only error reporting.
- [x] **The suite passes on all four platforms.** C64 was re-run here. The other platforms were checked in the first review, and the new tests name their target or use `TestTarget.Default`.
- [x] **`BenchmarkTests` and `SkillTests` are unchanged except where they show a `memory` block.** Both pass. Only `codes.md` gained the E0823 line.

The roadmap's items:

- [x] The project file as spec 12.4 gives it, with the schema at `schema/project-1.json`.
- [x] The `memory` object (8.4).
- [x] The CLI.
- [x] Removed from the language, with the move-it error and its JSON fix.
- [x] The language server.
- [x] Programs: a project file per example folder and per validation program.
- [ ] The guide and the skill: the skill is done. The guide belongs to the spec session.
- [x] Every new error has a test, E0823 included.
