# Review: M28b follow-up, the language server and the VS Code extension

Branch `m28b-lsp` at `fc683de`: 6 commits since the first review (`2084a86`), including a merge of `main`. Reviewed 2026-12-10.

Verdict: ready

`dotnet test` passes on the branch: 12,423 compiler tests passed, 19 skipped, and 51 CPU tests passed (exit code 0). Both must-fix items of the first review (`docs/reviews/m28b.md`) are fixed, and so are its three suggestions. Each fix has a test. I also checked each one with a script that sends JSON-RPC to the built `grousy lsp` over stdio. This review found nothing new to fix.

One "done when" item is still left to the developer: the check of the extension by hand in VS Code. This review ran unattended, so it could not drive the editor. The server side of that item is checked by script (below). The other two open items are not the coding session's: the guide section is the spec session's (question 226), and the release workflow can only run on a tag.

## Earlier must-fix items

### 1. Fixed: a file in a platform folder was checked through a main file of the folder above

`Workspace.ProgramOf` (`src/Grousy.Compiler/Server/Workspace.cs:92-109`) now looks in the platform folder first and in the folder above only after it. Within each folder it puts the open candidates first, the most recently opened first, then the rest by path. It returns the first candidate that imports the file. Spec 13's "opened most recently, or else the first found" still holds within each group.

Checked with the built server on Galaxy Stars. Opening only `src/nes/title.grousy` gives status `nes` with `main` = `src\nes\main.grousy` and no diagnostics. Before the fix there were two false E0406 errors and errors in other files. `nes/video.grousy` also belongs to `nes/main.grousy` now, where before it went to `check_player.grousy`. No false errors are published for any file. Test: `A_file_in_a_platform_folder_belongs_to_the_platform_folders_main_file_before_one_above`.

### 2. Fixed: errors for another target stayed after the target changed

`LanguageServer.RunPendingChecks` now records the (main, target) key that each open file was last checked through (`_programOf`). When a file's key changes and no open file uses the old key any more, `Clear` sends an empty list for every file that key reported. This happens before the new check is published, so a file that has errors under both keys ends up with the new ones. Keeping the reports per (main, target) is right: one main file can be checked for two targets at once, for its own program and as the fallback program of a platform-folder module.

Checked with the built server, in both ways the target can change:

- `grousy/setTarget` to `c64`. This is the review's case, and the test `Errors_for_one_target_are_cleared_when_another_is_chosen` covers it.
- Editing `default target nes` out of `main.grousy` (`didChange`). The NES-only E0406 in `m.grousy`, which is not open, gets an empty list. Then `main.grousy` is checked for the C64.

## Earlier suggestions

- **3, fixed.** `Ask` (`LanguageServer.cs:262-279`) asks a navigator over the latest check first. It uses the last clean check only when the latest has no answer. Test: `With_an_error_elsewhere_hover_and_definition_answer_from_the_latest_check_first`. It covers a new function's hover and the definition's line after a line is inserted.
- **4, fixed** by the same change as item 1. Candidates are checked in order, and the search stops at the first that imports the file. Galaxy Stars' `nes/title.grousy` now gets its first answer after one check of the program.
- **5, fixed.** A body that is not JSON, and a body that is JSON but not an object, both get `-32700` with `id: null`, and the server reads the next message. Checked with the built server (`{bad`, then `[1]`, then `shutdown`, which is answered) and by `A_message_that_is_not_json_gets_a_parse_error_and_the_server_goes_on`. If you check by hand, rebuild `src/Grousy.Cli` first: the coding worktree's `grousy.exe` was older than this commit, and the first try with it ended the process.

## Findings

None.

## Done when

- [x] The server's tests pass on all four platforms. The whole suite passes here. The status reports `LspServerTests` and `EditorTests` with each `GROUSY_TARGET`. The first review ran those with each target on an earlier commit, and the follow-up's changes are platform-neutral.
- [ ] In VS Code, Galaxy Stars' and smashy smashy's ports show errors as you type, hover with types, values and doc comments, and go to definition across modules and into `lib/`. The server does all of this, including for files in the platform folders now (checked by script over stdio). **Left to the developer:** this review ran unattended, so nobody installed the `.vsix` or checked the extension by hand in VS Code. Do this once after the merge (steps in `docs/status.md`, "Next step").
- [ ] The release workflow attaches the `.vsix`. It is written and looks right, but it cannot run before a tag (question 216's note).
- [ ] The guide has a chapter section on the editor. This is the spec session's part (question 226).
- [x] Benchmarks and `SkillTests` unchanged. The only exceptions are the moved columns and question 219's text, which decision 2026-12-10 asked for. The follow-up's commits touch neither.
