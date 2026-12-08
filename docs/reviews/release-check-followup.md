# Review: Release check, follow-up

Branch `release-check` (`d7087d0`..`775e997`: a merge of `main`, which brought only the first review, and one fix). Roadmap section "Release check". Earlier review: `docs/reviews/release-check.md`.

Verdict: ready

The earlier review's one must-fix item is fixed: smashy smashy's README no longer calls `src/apple2/` "in progress" in the description of the source folders, and no "in progress" is left anywhere in that README. `status.md` records the fix and the next step. On the branch the suite passes: 12,325 compiler tests passed and 18 skipped (the 17 `TERN_REAL` checks and `TERN_COMPARE`), and the 51 CPU tests. No code in `src/` changed, so the benchmarks and `SkillTests` stay as they were.

## Earlier review's must-fix items

1. Smashy smashy's README, `src/apple2/` "(in progress)": **fixed** in `775e997` (`examples/smashy-smashy/README.md:96`).

## Findings

None.

## Done when

- [x] `docs/status.md` up to date: done (first review), and it now records the fix.
- [x] Stale texts fixed: `raster.md` (first review) and smashy smashy's README (`775e997`).
- [x] A test that builds every example for its platforms: `Programs/ExampleBuildTests.cs` (first review).
- [x] The last check on the branch: the C64 suite passes (verified again here); `TERN_TARGET` atari, apple2 and nes, and `TERN_REAL` in VICE, Altirra, AppleWin and Mesen, pass according to `status.md` (not run again here; the fix changes only a README); benchmarks and `SkillTests` unchanged.
- [ ] Merged, with the suite and the `TERN_REAL` checks passing on `main`: after the merge.
