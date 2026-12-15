# Follow-up review: Build folders and project defaults (`build-folders`)

Branch `build-folders` at `14b96e6`. The first review (`build-folders.md`, at `12e4f64`) was ready, with one suggestion. Since then the branch has one merge of `main` (`c521899`, which brings in only the review file) and one commit, `14b96e6`, which acts on the suggestion.

## Verdict

Verdict: ready

- **Finding 1 of the first review (suggestion) is fixed.** `Project.Reader.ReadBuilds` (`src/Grousy.Compiler/Projects/Project.cs:210-219`) keeps the build names it has seen in a dictionary that ignores case. A second name that matches one of them gives E0825 at that name: "The builds 'c64' and 'C64' differ only in case, and would share one folder on Windows and macOS. Rename one of them". `Rename` is in `Diagnostic.FixVerbs`. JSON already rejects names that are exactly the same (E0773), so a match here can only be a difference in case. The check comes after E0792, so an invalid name is never added to the dictionary. As with every error in the reader, the error goes to the list and the other builds are still read.
- **The test:** `ProjectFileTests.Build_names_that_differ_only_in_case_are_an_error` checks the message and its place (line 1, column 66, the second name). `codes.md` gains only the E0825 line. `status.md` records the choice as question 234 (g), provisional, which is cheap to undo.
- `dotnet test` on the branch, in `../6502-language-dev`: 12,589 compiler tests passed (19 skipped), and CPU tests passed. Exit code 0, and the working tree was clean afterwards.
- No must-fix items and no new suggestions. The note for the spec session about `.gitignore` (the `build/` line, question 234 (a)) still applies. It belongs to the spec session and does not block the merge.

## Findings

None.

## Earlier review

- [x] Finding 1 (suggestion): builds whose names differ only in case share a folder. Fixed by E0825, with a test.

## Roadmap checklist ("done when")

The first review's checklist holds: every item was met at `12e4f64`. The only code change since then is the new check in the reader. It changes no output, `BenchmarkTests` passes, and in `SkillTests` only the E0825 line in `codes.md` changed.

- [x] Every program builds from its project file with the same bytes as before
- [x] Each new error has a test (E0825 included)
- [x] The suite passes (checked here on the C64; the other platforms are unaffected, since the check is in the reader)
- [x] `BenchmarkTests` unchanged
- [x] `SkillTests` unchanged except for project files, output paths, and `codes.md`
- [x] Build folders
- [x] Defaults
- [x] Programs (the `.gitignore` line is the spec session's)
- [x] The skill
