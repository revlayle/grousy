# Review: Release 0.6.0, follow-up (`release-0-6-0`)

Branch `release-0-6-0` at `68fbd722`, with `main` merged at `7cd64655`. Scope: the fix of the first review (`release-0-6-0.md`), which is the one commit `68fbd722`. The merge before it brings only that review file. The rest of the branch is as that review read it.

Verdict: ready

The suggestion is fixed. The commit changes `README.md` and `docs/status.md` only. Nothing new was found.

## Findings

None.

## The first review's findings

1. **Suggestion, the README's row about the examples does not name the cartridges: done.** `README.md:103` lists "cartridges for the C64 and the Atari". The examples exist: `cartridge.grousy` and `banks.grousy` for both machines, and `ultimax.grousy` for the C64.

Outside the branch, from the same review:

- The leftover `>>>` line in `docs/status.md` is gone, and no other conflict marker is in the file.
- For the spec session, still open: `docs/guide/README.md` has "about 2% larger", and the README has 1.5%. The branch's status says so.

## What was checked

- **The diff** of `68fbd722`, and that the merge `3fa14411` adds only the review file.
- **The README's count of reviews:** 208, the number of files in `docs/reviews/` on the branch. This file is one more; that needs no change.
- **ste-lint:** `README.md` 2.34 before and after, as the commit says.
- **Tests on the branch,** in Debug: 14,858 compiler tests passed, 33 skipped; 51 CPU tests passed. `GROUSY_PUBLISHED`: passed. The Release run was not repeated, since only the two documents changed after the first review's.

There are no provisional choices and no open questions on the branch.

## Done when

- [x] The tests pass, in Release too (Release: the first review, at `1a299726`).
- [x] `GROUSY_PUBLISHED` included.
- [x] The version is 0.6.0 in every place that `EditorTests` and `ReleaseTests` check.
- [ ] For the developer, after the merge: push `main`, wait for its tests, push the tag `v0.6.0`, read and publish the draft release. If the tag comes after 2026-12-28, change the date in the README (three places).
