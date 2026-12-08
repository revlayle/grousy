# Follow-up review: Release package (`release-package`)

Branch `release-package` at `58f87cc` ("Release package: review suggestions"), after the merge of `main` (`40ff82c`). The earlier review is `docs/reviews/release-package.md` (verdict ready, two suggestions, no must-fix items).

## Verdict

Verdict: ready

- Both suggestions of the earlier review are fixed, and the commit changes only documentation (`README.md`, `docs/release-notes/v0.1.0.md`, `docs/status.md`).
- `dotnet test` on the branch (coding worktree): 12,326 passed, 19 skipped (`GROUSY_COMPARE` and the `GROUSY_REAL` checks), 0 failed. No code changed since the earlier review, so benchmarks and `SkillTests` are unchanged.

## Earlier review's items

1. **The workflow cannot be run by hand before it is on `main`:** fixed. `docs/status.md`'s next step now reads: review, merge, then start the workflow by hand on `main`; a failure seen only on Linux or macOS goes to a new branch; the tag only after the dispatch run passes.
2. **The release notes name a `hello.grousy` the download does not have:** fixed. `docs/release-notes/v0.1.0.md:31-42` shows a six-line program to save as `hello.grousy` before the commands. Checked: copied from the notes, it builds for the C64 (`$0801-$0832`, 50 bytes), and `grousy run --target c64 hello.grousy --screen` shows `HELLO FROM GROUSY` on the first line. `README.md:48` names `examples/c64/hello.grousy` "with the examples from the repository", which says where the file comes from.

## Findings

None.

## Done when

- [ ] A `workflow_dispatch` run passes on all three machines and its zips work as in (3): the developer's, after the merge (the order is now in `docs/status.md`).
- [x] The suite, benchmarks and `SkillTests` are unchanged on Windows.
- [ ] The tag's run makes the draft release: the developer's, after the dispatch run.
- [x] Scope (unchanged since the earlier review): source-generated `JsonOutput` with a test on the trimmed build; the workflow; `workflow_dispatch` without a release; `grousy --version`; release notes with install and macOS quarantine steps and links to the guide.
