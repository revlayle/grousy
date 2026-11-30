# Review: MMC1 follow-up and overlay import warning, the first review's two suggestions

Branch `mmc1-followup` at `3d9db2a`. The first review, `docs/reviews/mmc1-followup-milestone.md`, was of `32913cc`:
ready, with two suggestions. This one covers what came after: `9da03d5` (the two suggestions), `3d9db2a` (the
status), and the merge of `main` in `fc61c45`, which brought in only that review's file. I also read the rest of
the branch's compiler, skill and smashy smashy changes again, but not its tests.

## Verdict

Verdict: ready

Both suggestions are done, and there are no new findings. In `src`, only a space and a comment changed since the
first review, so what the compiler does is the same.

What I ran, in the coding worktree:

- **`dotnet test`:** 12,021 compiler tests passed and 6 were skipped. My output left out the CPU tests' result, so
  I ran that project again by itself: 50 passed.
- **Scratch programs** with the branch's CLI, on `nrom` only, for the new comment (finding 2 below).
- **A full rebuild of `src/Tern.Compiler`:** one warning, the CS8602 that the status reports at
  `Checker.Banks.cs:33`. `git blame` dates the line 2026-11-14, as the status says.

Not run: the tests with `TERN_TARGET` nes, atari and apple2 (the first review ran them, before the space and the
comment changed), the first review's comparison of smashy smashy's Apple II build, the status's comparison of 128
builds, and any machine emulator (VICE, Altirra, AppleWin or Mesen).

## Findings

None.

## The first review's findings

It had no must-fix items.

- [x] **1. A missing space** (`Checker.Warnings.cs:74`): it is now `|| !module`. A search of the `.cs` files in
  `src` finds no `||!` or `&&!`.
- [x] **2. The comment on `NoMainOnCartridge`** (`Checker.cs:311`): it now names the two errors that following the
  fix avoids, and says that the table's address and its functions can still have errors of their own. This matches
  the code and these programs:
  - **`export f`:** the fix is to add `main`, and remove the line or give its table an address. With an empty `f`,
    the program builds either way: with `export f @ $E000`, or without the line (`f` is then warned as unused).
    Adding only `main` gives the error for an `export` without an address, which the full fix avoids.
  - **`export f @ $E000`:** the fix is only to add `main`. The program that builds above is this one with `main`.
  - **`export api`, `export api @ $E000` and `export api, f`** (`api` is a module): the fix is to add `main` and
    remove the line. I followed it for `export api`. The program builds, with a warning that the import is unused,
    or with no warning when `main` calls `api.f()`. With `main` added and the line kept, `export api` gives the
    error for an `export` without an address, and `export api @ $E000` the one for exporting a module.
  - **The errors that can remain:** `export f @ $E000` with a parameter in memory gives the first review's error at
    4:8. A table at `$0300` gives the error about its address.

## Provisional choices

Questions 202 and 203 are as they were in the first review. Neither blocks, and both are cheap to undo.

## "Done when"

No behavior has changed since the first review, so its results for these items still hold. This time I only ran
what is listed above.

- [x] **Both errors and the warning's exception are built with their tests:** the suite passes.
- [x] **The other targets' binaries and all other messages are unchanged:** since the first review, only a space
  and a comment changed in `src`. I did not compare builds.
- [x] **Smashy smashy's Apple II build gives the same files without `_ATTRACT`:** from the first review's
  comparison, not repeated. Its source has not changed since then.
- [x] **The benchmarks are unchanged:** `BenchmarkTests` passes, and the branch does not change its baseline.

For the spec session after the merge, as in the first review: spec 8.5, 12.2 (`mmc1.select`), 12.3 and 13 still
describe parts of this milestone as not built yet. Questions 202 and 203 are also open.
