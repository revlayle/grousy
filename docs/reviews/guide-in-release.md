# Review: The guide in the release

Branch `guide-in-release` at `16440a74`, against `main` at `3896a205`. Reviewed 2026-12-22.

Verdict: ready

The zip has the guide and the logo, the links that leave it become GitHub addresses, and the check fails on a broken link with its file and the link. One "done when" item is still open, and it cannot be closed before the merge without the developer: the workflow run by hand on GitHub, for the four machines (below). The compiler did not change.

## Findings

None.

## What was checked

- **Tests:** `dotnet test` on the branch: 13,054 compiler tests passed and 20 skipped, 51 CPU tests passed, none failed. The two new tests ran (they skip only without `pwsh`).
- **The job's steps, on Windows:** "Publish" and "Try the download" were taken from the branch's `release.yml` and run for `win-x64` in a temporary worktree, with `Compress-Archive` and `Expand-Archive` between them as in the workflow. Both passed, the zip holds `docs/guide/` (16 files) and `docs/logo.svg`, and its links name the commit, as for a run by hand.
- **The rewrite:** before it, the check finds 27 links that leave the zip, 9 in `README.md` and 18 in the guide. After it with `-Ref v1.2.3`, the check passes. A comparison of the folder before and after shows only link changes. Links inside the guide and to the logo, `LICENSE` and `lib/LICENSE` stay relative.
- **A second opinion on the links:** a separate, simpler script that does not skip code found no relative link without its file, and every rewritten address names a file (`blob`) or a folder (`tree`) in the repository. Thus the script's code-skipping hides no link in today's pages.
- **A broken link:** `[broken](../spec-v9.md)` added to a copy of `02-language.md` gives "docs/guide/02-language.md: the link '../spec-v9.md' names no file or folder in the zip" and exit code 1. The rewrite leaves such a link alone, so it is not hidden behind a GitHub address.
- **Windows line ends:** the repository has no `.gitattributes`, so a checkout can have CRLF. The pages with CRLF give the same links as with LF, and the check also works with the script itself in CRLF.
- **Failure stops the job:** the steps use `bash` with `-e`, so the script's exit code 1 (or an exception) fails them.
- **Provisional choices:** the branch marks none.

## Not checked

- Linux and macOS. The script uses only PowerShell 7 and `git`, and compares names with their case on every machine, but it was run on Windows only.
- A link's `#section` is not checked by the script. The roadmap asks only for files and folders.

## Done when

- [ ] The workflow run by hand makes the four machines' zips with the guide: **the developer's, after the merge** (push `main`, then Actions, Release, Run workflow). Only `win-x64` was tried here
- [ ] The link check passes on each: passes on `win-x64`; the other three come with the same run
- [x] It fails when a link is broken on purpose (tried, not committed)

Scope item "the release notes of the next release say that the guide is in the download": there is no file for the next release's notes yet, so the line is kept in `docs/status.md` (Known limitations) for the session that writes them.
