# Review: lsp-uri-fix, and the 0.3.0 release commits

These changes were merged and released before any review, because a weekly usage limit was close. This review covers everything on `main` after the M28b merge (`2730dab`), up to `e012e77`. Reviewed 2026-12-12.

- `91ab80b` Language server: read VS Code's file URIs with an encoded drive colon
- `84ae656` VS Code grammar: a string starts at its opening quote
- `4842bf3` Merge lsp-uri-fix (no review file before this one)
- `7ee0d6d` Release 0.3.0: version and release notes (tagged `v0.3.0`, pushed)
- `e012e77` README: status and how Grousy was made, as of v0.3.0

Verdict: ready

`dotnet test` on `main` at `e012e77` passes: 12,428 compiler tests passed and 19 were skipped (exit code 0). Both fixes are correct and small, and each has a test. I checked that both tests catch the bugs: in a temporary worktree I put back the code from before each fix. `A_uri_written_as_vs_code_writes_it_finds_the_files_imports` then fails, and so do two of the four rows of `The_grammar_starts_a_string_at_its_opening_quote`: the plain string and the plain character. The two encoded rows passed before the fix too, which is correct. The release commit and the README hold no code. Their claims match the repository. One suggestion, about `docs/status.md`.

## Checks

### `Lsp.PathOf` (`src/Grousy.Compiler/Server/LanguageServer.cs:11-18`)

- **Correct for VS Code's form.** `file:///c%3A/dir/x.grousy` gives `LocalPath` = `/c:/dir/x.grousy`. The code strips the leading `/`, and `GetFullPath` then gives `c:\dir\x.grousy`. Before the fix, `GetFullPath` read `/c:/...` as rooted on the current drive, so every import of an open file was looked up under a path that does not exist (E0598).
- **Other URI forms are unchanged.** In `file:///C:/...`, the form the tests and `Lsp.UriOf` write, `LocalPath` already has no leading slash. A UNC URI (`file://server/share/x`) gives `\\server\...`, and its first character is not `/`. On Linux and macOS the strip never runs, so `/home/...` is untouched.
- **A small drive letter is safe.** The path now starts `c:` where `UriOf` would write `C:`. Every path comparison in the server ignores case on Windows: `Paths`, `_pending` and `Workspace.SamePath`. The new test opens the file through a lower-case, encoded URI, and it gets no errors.
- **Answers go back under VS Code's own URI.** Diagnostics for an open file use the URI it was opened with (`_workspace.Open(file)?.Uri`, lines 227 and 248). Files that are not open get `Lsp.UriOf`'s `file:///C:/...`, and VS Code's URI parser treats that as the same resource. Go to definition works the same way.

### The grammar (`editors/vscode/syntaxes/grousy.tmLanguage.json:36,43`)

- With `\b` inside the optional encoding group, a string with no encoding starts at its quote, whatever comes before it (a space, `=`, `(`). With an encoding, `\b` still has to hold before the name. So `ab"x"` cannot start matching in the middle of the word: from `b` there is no word boundary, and with the group empty the next character must be the quote. A quote right after an identifier always means an encoding (spec 2), so the grammar reads it that way.
- The test runs each `begin` pattern through .NET's `Regex` and checks where the leftmost match starts, across both patterns. That is the same order of choice that TextMate uses. These patterns use only constructs that .NET and Oniguruma treat alike.

### The release and the README

- `Directory.Build.props`, `plugin.json`, the extension's `package.json` and `package-lock.json` all say 0.3.0. The marketplace points at `ref: v0.3.0`. `ReleaseTests` and `EditorTests` check that they agree, and they pass.
- The release notes name downloads that match `release.yml`: four RIDs, `grousy-$v.vsix`, and `skills/grousy/` in the zips. `--check`, the status-bar target picker, `grousy.path` and the files the links point to all exist. The claim "Same bytes and cycles as 0.2.0" holds: `BenchmarkTests` passes, and no commit since `v0.2.0` changed its baseline.
- The README's counts match the repository. There are 1,574 commits, 197 dated decisions (`## 20..-..` headings), 129 reviews before this one and 12,428 compiler tests. `tools/cycle.ps1` was added on 2026-11-29. The merge session is in `docs/workflow.md`.

## Findings

### 1. Suggestion: `docs/status.md` does not mention the fix, and its "Current" section is out of date

`docs/status.md:7-27` still names M28b on branch `m28b-lsp`, "ready for the follow-up review". Its next step is that review. But M28b has been merged, `lsp-uri-fix` has been merged and released as 0.3.0, and the roadmap's next milestone is M28c. Nothing records the two fixes, their tests, or the fact that they went out unreviewed. A coding session that starts fresh reads this section first and would get the wrong picture.

Fix: add a short entry for `lsp-uri-fix` that gives the two bugs, the commits, the tests, and this review. Then set "Current" and "Next step" to M28c. A related note for later reviews: M28b's tests built every URI with `Lsp.UriOf`, so they never sent the form that VS Code sends. The new test covers that form. Any later server test that depends on the URI should use VS Code's form too.

## Done when

This branch had no roadmap milestone. Its own criteria:

- [x] An open file's imports are found when VS Code sends `file:///c%3A/...` (test, checked to fail without the fix)
- [x] A plain string or character after a space or `=` is coloured from its opening quote, and encoded ones still colour the encoding (test, checked to fail without the fix)
- [x] The whole suite passes on `main` after the merge and the release commits
- [x] The version numbers agree (`ReleaseTests`, `EditorTests`), and the release notes and README match the repository
- [ ] `docs/status.md` records the fix and names the next milestone (finding 1)
