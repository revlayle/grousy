# Follow-up review: Cleanup: architecture findings (`cleanup-architecture`)

Branch `cleanup-architecture` at `7ffbf75`. Since the first review (`docs/reviews/cleanup-architecture.md`, at `f310670`): a merge of `main` (`d8535aa`, which brought only the first review's file) and one commit for the review's two suggestions (`7ffbf75`).

## Verdict

Verdict: ready

- The first review had no must-fix items. Both of its suggestions are fixed (below).
- **`dotnet test` on the branch:** 12,497 compiler tests passed, 19 skipped, exit code 0. The same count as at the first review and on `main`.
- **Rule 1's comparison from two checkouts:** I ran `compare-outputs.ps1` from a clean temporary worktree at `7ffbf75`, then from the coding worktree, which has untracked build files (`examples/c64/player.prg` among them), with `-Against` the clean run: **identical, 422 files in 150 builds**. `player_host` on the C64 now reports both errors from either checkout (the missing `player_api` and E0363). This is the false difference that the first review found, and it is gone.
- The only change to `src/` since the first review is the field rename in `LanguageServer`. No behaviour changes, so the first review's comparison against `main` still holds.

## Earlier review's items

1. **Suggestion 1 (comparison script copied untracked files): fixed.** `tests/tools/compare-outputs.ps1:26-34` copies only the files that `git ls-files -z examples validation` lists, creating each folder, and throws if `git` fails. `$LASTEXITCODE` still holds `git`'s exit code at the check, because the rest of the pipeline is cmdlets. The tracked files are 102 in `examples/` and 152 in `validation/`. Modified tracked files are copied as they are in the working tree, which is what a run on uncommitted work needs.
2. **Suggestion 2 (`LanguageServer.send`): fixed.** The field is `_send` (`src/Grousy.Compiler/Server/LanguageServer.cs:38,43`) and all six uses were renamed.

## Findings

None.

## Done when

- [x] The six changes are on the branch, each in its own commit (they reach `main` with `/merge`).
- [x] Rule 1's comparison shows identical outputs. The first review confirmed it against `main`. This review confirmed that the script now gives the same 422 files from a clean checkout and from the coding worktree.
- [x] The test count (12,497 passed, 19 skipped), every assertion, `BenchmarkTests` and `SkillTests` are unchanged. The follow-up commit touches no test.
- [x] Rule 4's figures are in `docs/status.md` and within 5%. The follow-up changes no code that the figures measure.
- [x] A review confirms that no behaviour changed: the first review, plus this one for the follow-up commit.
- [x] Finding 4's `--json` corpus includes E0363, E0594 and E0596.
- [x] Finding 12: no type is public beyond the decision's list except question 231's four. That question is not blocking.
