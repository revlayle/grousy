# Follow-up review: `default-target-everywhere`

Branch `default-target-everywhere` at `f03f002`. Since the first review (`docs/reviews/default-target-everywhere.md`, ready, 1 suggestion), the branch has merged `main` (which brought only that review file, `c6b730f`) and made one commit, `f03f002`, which changes only `docs/status.md`.

Verdict: ready

The first review's one suggestion is fixed: question 225 in `docs/status.md` now says the developer's request answered it, names what the branch built (the Apple II and NES examples and the single-machine validation programs, with `validation/all/` and the overlay `greet.grousy` left without the line), and notes that decision 221 could name all four machines. The "Current" section says the branch is ready for `/merge`. No code, example or test changed since the first review. `dotnet test` passes on the branch: 12,454 compiler tests passed (19 skipped) and 51 CPU tests.

## Findings

None.

## Earlier review

- Finding 1 (suggestion, question 225 still open in `docs/status.md`): fixed in `f03f002`.

## Checklist

There is no roadmap milestone; the task's own scope, from `docs/status.md`, as in the first review:

- [x] The NES examples (`caves`, `hello`, `scroll`) name `nes`.
- [x] The Apple II examples (`files`, `hello`, `hires`) name `apple2`; the overlay `greet` does not.
- [x] The single-machine validation programs (`valley`, `picture`, `rainbow`, `bars`) name their machine; `validation/all/` is unchanged.
- [x] Tests in `ExampleBuildTests` cover the examples of all four machines and every folder under `validation/<machine>/`.
- [x] `BenchmarkTests` and `SkillTests` unchanged.
- [x] `dotnet test` passes.
